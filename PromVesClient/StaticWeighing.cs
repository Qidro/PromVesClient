using DocumentFormat.OpenXml.Drawing;
using DocumentFormat.OpenXml.Office2010.ExcelAc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PromVesClient.DTO;
using PromVesClient.Service;
using PromVesClient.Service.StaticWeighingService;
using PromVesClient.Service.TcpService;
using Serilog.Core;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Windows.Forms;
using static System.Runtime.InteropServices.JavaScript.JSType;


namespace PromVesClient
{
    public partial class StaticWeighing : Form
    {
        //DI
        private readonly CurrentUserService _currentUserService;
        //логи
        private readonly ILogger<StaticWeighing> _logger;

        private readonly StaticWeighingService _staticWeighingService;
        private readonly PhotofixationService _photofixationService;
        //обьект, который отвечает за подключение/отключение/получение данных сервера
        private readonly TcpService _tcpService;
        //отдельный канал команд камеры (тот же IP, порт 5005):
        //отправка StartCapture/EndCapture и приём данных сервера
        private readonly TcpService _commandTcpService;
        // Отдельный канал распознавания вагонов (порт 5007).
        private readonly TcpService _recognitionTcpService;

        //private TcpClient? _client;
        //private NetworkStream? _stream;
        //private CancellationTokenSource? _cts;

        //коллекциями с ссылка на картинки 
        private List<PictureBox> pictureBoxesList;
        private ScottPlot.Plottables.Signal signal;
        //сохранение ссылок на обьекты графиков
        private List<ScottPlot.WinForms.FormsPlot> plots;
        //сохранение ссылок на обьекты надписей
        private List<Label> labelsList;
        //
        private List<ReferenceDataDto> ReferenceWagonList;
        //Предназначен для создания точек на графике
        private readonly Queue<decimal>[] values;

        //таймер предназначен для создания точек для 4 графиков
        private readonly System.Windows.Forms.Timer graphTimer = new();
        //переменная предназначенная для соханения данных веса с бортов
        private readonly decimal[] cartSideWeights;
        //изнчальные данные взвешивания
        private List<decimal> cartAxesWeightsList = new List<decimal> { 0, 0, 0, 0 };
        //переменная, которая сохраняет полученные значения для расчета стабильности
        private decimal[] stableWeight = new decimal[100];
        //Полный набор значений, полученный от сервера.
        //При GraphsCount = 6 массив содержит шесть значений:
        //  0 и 1 — левая и правая стороны первой платформы;
        //  2 и 3 — левая и правая стороны второй платформы;
        //  4 и 5 — левая и правая стороны третьей платформы.
        //Этот массив хранит исходные данные, чтобы при переключении режима
        //можно было повторно выбрать нужные значения без нового сообщения сервера.
        private readonly decimal[] serverWeights;

        //Флаг текущего режима длины вагона:
        //false — стандартная длина, используются значения 0, 1, 2, 3;
        //true — удлинённая длина, используются значения 0, 1, 4, 5.
        private bool isExtendedLengthMode;
        private volatile bool _isClosing;
        private volatile bool _isWeighingActive;
        private int _reconnectInProgress;
        //Отдельный флаг переподключения для канала команд (порт 5005).
        //Каналы веса (5002) и команд (5005) живут независимо: обрыв одного
        //не должен останавливать переподключение другого, поэтому флаги разные.
        private int _commandReconnectInProgress;
        //Последняя команда, успешно отправленная камере ("StartCapture"/"EndCapture").
        //После переподключения канала 5005 её нужно повторить, иначе сервер
        //останется в старом состоянии и захват видео не возобновится.
        private string? _lastCaptureCommand;

        //Ожидание ответа сервера на команду CapturePhoto (канал команд, порт 5005).
        //Ответ сопоставляется с запросом по requestId: сервер может прислать
        //ответ на устаревшую команду, и его нельзя принимать за текущий.
        private readonly object _capturePhotoLock = new();
        private TaskCompletionSource<CapturePhotoResponseDto>? _pendingCapturePhoto;
        private string? _pendingCapturePhotoRequestId;

        //Максимальное время ожидания ответа сервера на команду CapturePhoto.
        private const int CapturePhotoResponseTimeoutMs = 15000;
        //Максимальное время ожидания записи команды CapturePhoto в сокет.
        private const int CapturePhotoSendTimeoutMs = 5000;
        //Настройки разбора JSON-ответов сервера (имена полей в ответе могут
        //отличаться регистром).
        private static readonly JsonSerializerOptions CameraJsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        //Таймер периодической проверки канала команд (порт 5005).
        //По этому порту данные могут не приходить очень долго, поэтому следить
        //за связью по приёму сообщений нельзя — проверяем само TCP-соединение.
        private readonly System.Windows.Forms.Timer commandChannelTimer = new();
        //Интервал проверки живости канала команд.
        private const int CommandChannelCheckIntervalMs = 30000;
        //Пауза между попытками переподключения канала команд.
        private const int CommandChannelReconnectDelayMs = 5000;
        //Ограниченное число попыток отправки завершающей команды (EndCapture).
        //Отправка идёт в фоне, поэтому окончание взвешивания не ждёт 5005.
        private const int FinalCaptureCommandAttempts = 3;
        //Максимальное время ожидания одной попытки отправки завершающей команды.
        //Ограничение нужно, если SendMessageAsync зациклится на «наполовину живом» сокете.
        private const int FinalCaptureCommandTimeoutMs = 2000;
        // Не допускает повторный запуск фильтра во время обновления элементов ComboBox.
        private bool _isFilteringWagonNumbers;
        //Пауза между попытками отправки завершающей команды.
        private const int FinalCaptureCommandDelayMs = 500;
        //Номер текущего взвешивания. Фоновая отправка EndCapture проверяет его,
        //чтобы не отключить канал 5005 уже начавшегося нового взвешивания.
        private int _weighingSession;
        //поля предназначенные для передачи данных в методы сохранения данных  в БД
        private decimal TareWeight;
        private decimal GrossWeight;
        private decimal LoadCapacity;
        private Guid IdReceipt;
        //количества платформ
        private int CountPlatform;
        private decimal? InvoiceWeighing;

        // Имена файлов, полученные от сервера фотофиксации.
        // Эти значения сохраняются в MediaWeighings после записи самого взвешивания.
        private string? fileNameVideo;
        private string? fileNamePhoto;
        // PhotofixationService сохраняет имена файлов и пути к ним в БД.
        // StaticWeighing передаёт ему идентификатор созданной записи Weighing.
        // Конструктор настраивает форму, графики, табло и подписывает форму на события TCP-сервисов.
        public StaticWeighing(ILogger<StaticWeighing> logger, StaticWeighingService staticWeighingService, PhotofixationService photofixationService, CurrentUserService currentUserService, TcpService tcpService,
            [FromKeyedServices("CommandTcpService")] TcpService commandTcpService,
            [FromKeyedServices("RecognitionTcpService")] TcpService recognitionTcpService)
        {
            _staticWeighingService = staticWeighingService;
            _photofixationService = photofixationService;
            _logger = logger;
            _currentUserService = currentUserService;
            _tcpService = tcpService;
            _commandTcpService = commandTcpService;
            _recognitionTcpService = recognitionTcpService;
            int graphCount = _currentUserService.GetGraphsCount();

            //Сервер при GraphsCount = 6 присылает данные для трёх платформ,
            //но форма должна отображать только четыре графика: по два значения
            //для выбранной конфигурации вагона. Поэтому количество элементов
            //интерфейса отделено от количества входных значений сервера.
            int displayedGraphCount = graphCount == 6 ? 4 : graphCount;

            //Очередь values содержит историю точек для каждого отображаемого графика.
            //Количество очередей равно числу графиков на форме, а не числу значений
            //в сообщении сервера.
            values = new Queue<decimal>[displayedGraphCount];
            //количества платформ
            CountPlatform = displayedGraphCount;
            for (int i = 0; i < displayedGraphCount; i++)
            {
                values[i] = new Queue<decimal>();
            }
            cartSideWeights = new decimal[displayedGraphCount];

            //serverWeights должен иметь размер graphCount, потому что в нём
            //сохраняется всё сообщение сервера, включая значения невидимой
            //в текущем режиме третьей платформы.
            serverWeights = new decimal[graphCount];
            InitializeComponent();
            //отображения кнопки переключения учета веса платформ
            if (graphCount != 3  && graphCount != 6)
            {
                btnSwitchingPlatform.Visible = false;
            }
            else
            {
                btnSwitchingPlatform.Visible = true;
            }
            comboBoxVagonNumber.DropDownStyle = ComboBoxStyle.DropDown;
            if (_currentUserService.Recognition == false)
            {
                comboBoxVagonNumber.DropDown += comboBoxVagonNumber_DropDown;
                comboBoxVagonNumber.SelectedIndexChanged += comboBoxVagonNumber_SelectedIndexChanged;
                comboBoxVagonNumber.TextUpdate += comboBoxVagonNumber_TextUpdate;
            }
            //регистрации метода на ожидание новых данных
            _tcpService.MessageReceived += ProcessMessage;
            //регистрация метода на ожидание ошибок
            _tcpService.ConnectionError += OnConnectionError;
            //приём данных канала команд (5005): на время теста показываем полученное в MessageBox
            _commandTcpService.MessageReceived += OnCommandMessageReceived;
            // Приём номеров вагонов от сервера распознавания (порт 5007).
            _recognitionTcpService.MessageReceived += OnRecognitionMessageReceived;
            _recognitionTcpService.ConnectionError += OnRecognitionConnectionError;
            //ошибки канала команд не должны влиять на взвешивание — только лог
            //и отдельное (независимое от канала веса) переподключение этого канала
            _commandTcpService.ConnectionError += OnCommandConnectionError;
            //добавляем при закрытии формы проверку на окончания взвешивания
            this.FormClosing += Form1_FormClosing;
            //formsPlot1.Plot.Axes.Bottom.TickLabelStyle.IsVisible = false;
            //formsPlot1.Refresh();
            //сохраняем обьекты label в List
            labelsList = new()
            {
                lblPlatform1Left,
                lblPlatform1Right,
                lblPlatform2Left,
                lblPlatform2Right
            };
            //сохраняем обьекты в List
            plots = new()
            {
                formsPlot1,
                formsPlot2,
                formsPlot3,
                formsPlot4
            };
            //отображение label согласно количеству графиков
            for (int i = 0; i < displayedGraphCount; i++)
            {
                labelsList[i].Visible = true;
                //labelsList[i].Font.Size = 14;
                //labelsList[i].Font = new Font(label1.Font.FontFamily, 25);
            }
            //отображение графиков согласно их количеству
            for (int i = 0; i < displayedGraphCount; i++)
            {
                plots[i].Visible = true;
                plots[i].Plot.Axes.Bottom.TickLabelStyle.IsVisible = false;
            }
            //1078; 668
            //74; 806
            if (graphCount == 1)
            {
                plots[0].Size = new Size(1078, 668);
                labelsList[0].Font = new Font(label1.Font.FontFamily, 25);
                labelsList[0].Location = new System.Drawing.Point(74, 776);
            }
            //изменяем размер формы для двух графиков
            if (graphCount == 2)
            {
                this.Size = new Size(1561, 558);
            }
            graphTimer.Interval = 1000; // 1 секунда
            //сохраняем функцию, которая будет работать с тиком
            graphTimer.Tick += GraphTimer_Tick;

            //таймер проверки живости канала команд (порт 5005):
            //при обрыве запускает отдельное переподключение этого канала
            commandChannelTimer.Interval = CommandChannelCheckIntervalMs;
            commandChannelTimer.Tick += CommandChannelTimer_Tick;
            formsPlot1.Refresh();
            //сохраняем ссылки
            pictureBoxesList = new List<PictureBox>
            {
                pictureBox6,
                pictureBox5,
                pictureBox4,
                pictureBox3,
                pictureBox2,
                pictureBox1
            };
            //var f = Properties.Resources._00;

            //задаем изначальное на табло (все нули)
            pictureBox1.Image = Properties.Resources._00;
            pictureBox2.Image = Properties.Resources._00;
            pictureBox3.Image = Properties.Resources._00;
            pictureBox4.Image = Properties.Resources._0t;
            pictureBox5.Image = Properties.Resources._0;
            pictureBox6.Image = Properties.Resources._0;
        }
        private void pictureBox1_Click(object sender, EventArgs e)
        {
            //pictureBox1.Image = Properties.Resources._1t;
        }
        //подгрузка данных
        private async void StaticWeighing_Load(object sender, EventArgs e)
        {
            if (_currentUserService.Recognition == false)
            {
                await GetWagonReference();
            }
        }
        private async Task GetWagonReference()
        {
            var result = await _staticWeighingService.GetWagonInfoAsync();
            if (result.Success == false)
            {
                MessageBox.Show($"Произошла ошибка получения вагонов из справочника, причина: {result.Message}", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            else
            {
                ReferenceWagonList = result.Data;
                foreach (var item in ReferenceWagonList)
                {
                    comboBoxVagonNumber.Items.Add(item.WagonNumber);
                }
                //comboBoxVagonNumber
                //MessageBox.Show(ReferenceWagonList[1].WagonNumber.ToString());
                //comboBoxVagonNumber
            }
        }

        // Подключает канал распознавания вагонов к порту 5007.
        private async Task ConnectRecognitionChannelAsync()
        {
            if (_recognitionTcpService.ServerConnected)
                return;

            try
            {
                await _recognitionTcpService.ConnectAsync(5007);
                _logger.LogInformation("Успешное подключение к серверу распознавания на порту 5007.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Не удалось подключиться к каналу распознавания (порт 5007).");
                InvokeOnUiThread(() => MessageBox.Show(
                    $"Не удалось подключиться к каналу распознавания (порт 5007): {ex.Message}",
                    "Ошибка подключения распознавания",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning));
            }
        }

        // Обрабатывает разрыв соединения с каналом распознавания.
        private void OnRecognitionConnectionError(Exception exception)
        {
            _logger.LogWarning(exception, "Потеряна связь с каналом распознавания (порт 5007).");
        }

        // Разбирает JSON-сообщение от сервера распознавания и добавляет номер вагона в ComboBox.
        private void OnRecognitionMessageReceived(string message)
        {
            if (!_currentUserService.Recognition || string.Equals(message.Trim(), "Ping", StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                RecognitionData? recognitionData = JsonSerializer.Deserialize<RecognitionData>(
                    message,
                    CameraJsonOptions);

                string wagonNumber = recognitionData?.Number.Trim() ?? string.Empty;
                if (wagonNumber.Length == 0)
                    return;

                InvokeOnUiThread(() =>
                {
                    // Сначала ищем номер среди уже добавленных элементов, чтобы не создавать дубликат.
                    int itemIndex = -1;
                    for (int i = 0; i < comboBoxVagonNumber.Items.Count; i++)
                    {
                        if (string.Equals(
                            comboBoxVagonNumber.Items[i]?.ToString(),
                            wagonNumber,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            itemIndex = i;
                            break;
                        }
                    }

                    if (itemIndex < 0)
                    {
                        comboBoxVagonNumber.Items.Add(wagonNumber);
                        itemIndex = comboBoxVagonNumber.Items.Count - 1;
                    }

                    // Выбираем полученный номер, в том числе если он уже был в списке.
                    comboBoxVagonNumber.SelectedIndex = itemIndex;
                });
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Не удалось разобрать данные распознавания: {Message}.", message);
            }
        }

        private void pictureBox6_Click(object sender, EventArgs e)
        {

        }

        // Выполняет действие в UI-потоке, если форма ещё существует и не закрывается.
        private void InvokeOnUiThread(Action action)
        {
            if (_isClosing || IsDisposed || Disposing || !IsHandleCreated)
            {
                return;
            }

            if (!InvokeRequired)
            {
                action();
                return;
            }

            try
            {
                BeginInvoke(action);
            }
            catch (InvalidOperationException)
            {
            }
        }

        private void label1_Click(object sender, EventArgs e)
        {

        }

        private void label2_Click(object sender, EventArgs e)
        {

        }

        private void label3_Click(object sender, EventArgs e)
        {

        }

        private void comboBox2_SelectedIndexChanged(object sender, EventArgs e)
        {

        }
        // Подключает форму к серверу или завершает текущее взвешивание и отключает соединение.
        private async void button2_Click(object sender, EventArgs e)
        {
            if (btnWeighing.Text == "Начать взвешивание")
            {
                try
                {
                    //_client = new TcpClient();
                    //подключение локального ip адреса
                    //IPAddress ipAddress = await _staticWeighingService.GetLocalIPAddressAsync();
                    //подключение в серверу
                    //await _client.ConnectAsync(ipAddress, 5002)
                    //.WaitAsync(TimeSpan.FromSeconds(5));
                    await _tcpService.ConnectAsync(5002);
                    // _stream = _client.GetStream();

                    // _cts = new CancellationTokenSource();



                    //_ = _tcpService.ReceiveMessagesAsync(_tcpService.Token);
                    //для отладки
                    //MessageBox.Show("Подключено");

                    //начали взвешивание - данные можно сохранить
                    btnSaveWeight.Enabled = true;
                    graphTimer.Start();
                    IdReceipt = Guid.NewGuid();
                    _isWeighingActive = true;
                    //новый номер взвешивания: старая фоновая задача завершения
                    //канала команд увидит несовпадение и не тронет новый канал
                    Interlocked.Increment(ref _weighingSession);
                    //новое взвешивание — прежняя команда камеры больше не актуальна
                    _lastCaptureCommand = null;

                    if (_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
                    {
                        // Второе соединение к тому же IP, но на порт 5005 — канал команд.
                        await ConnectCommandChannelAsync();
                        // Периодически проверяем живость канала команд: данные по
                        // нему могут не приходить долго, поэтому обрыв определяем
                        // не по молчанию сервера, а по состоянию сокета.
                        commandChannelTimer.Start();
                        // Уведомляем сервер о начале захвата. Ошибка связи не должна
                        // отменять локальное начало операции взвешивания.
                        await TrySendCaptureCommandAsync("StartCapture");
                    }
                    if (_currentUserService.Recognition)
                    {
                        await ConnectRecognitionChannelAsync();
                        await TrySendCaptureCommandAsync("StartRecognitionWagon");
                    }

                    btnWeighing.Text = "Закончить взвешивание";
                }
                catch (Exception ex)
                {
                    _logger.LogError("Ошибка: " + ex.Message.ToString());
                    //_cts?.Cancel();

                    //_stream?.Close();
                    //_client?.Close();
                    await _tcpService.DisconnectAsync();
                    //закрываем и канал команд, если он успел подключиться
                    commandChannelTimer.Stop();
                    await _commandTcpService.DisconnectAsync();
                    await _recognitionTcpService.DisconnectAsync();
                    //MessageBox.Show("Соединение закрыто");
                    graphTimer.Stop();
                    MessageBox.Show(
                    ex.Message,
                    "Ошибка",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                }

            }
            else
            {
                //_cts?.Cancel();

                //_stream?.Close();
                //_client?.Close();
                // Сначала помечаем взвешивание завершённым: все фоновые циклы
                // переподключения (канал веса 5002 и канал команд 5005) должны
                // прекратиться, иначе они могут ждать сеть и мешать окончанию.
                _isWeighingActive = false;
                //канал команд больше не проверяем: взвешивание завершено
                commandChannelTimer.Stop();

                if (_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
                {
                    // Отправка EndCapture и последующее отключение порта 5005
                    // выполняются в фоне: окончание взвешивания не ждёт канал
                    // команд, даже если он отвалился. Число попыток ограничено,
                    // при неудаче — только лог.
                    _ = FinishCommandChannelAsync(
                        "EndCapture",
                        Volatile.Read(ref _weighingSession));
                }
                else
                {
                    // Камера не используется — канал команд не нужен, закрываем сразу.
                    await _commandTcpService.DisconnectAsync();
                }

                await _tcpService.DisconnectAsync();

                //MessageBox.Show("Соединение закрыто");
                graphTimer.Stop();

                btnWeighing.Text = "Начать взвешивание";
            }
        }

        // Подключает канал команд к тому же IP, но на порт 5005.
        // Ошибка подключения не отменяет взвешивание — только предупреждение.
        // showErrorMessage = false используется при внутренних повторах, чтобы
        // не показывать пользователю несколько окон подряд.
        private async Task ConnectCommandChannelAsync(bool showErrorMessage = true)
        {
            // Уже подключены — повторное подключение не требуется.
            if (_commandTcpService.ServerConnected)
            {
                return;
            }

            try
            {
                await _commandTcpService.ConnectAsync(5005);
                _logger.LogInformation("Успешное подключение к серверу 5005 порта");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Не удалось подключиться к каналу команд (порт 5005).");

                if (showErrorMessage)
                {
                    InvokeOnUiThread(() => MessageBox.Show(
                        $"Не удалось подключиться к каналу команд (порт 5005): {ex.Message}",
                        "Ошибка подключения",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning));
                }
            }
        }

        // Безопасно отправляет команду управления захватом через канал команд (порт 5005).
        // Если команду отправить не удалось (нет соединения или запись в сокет не прошла),
        // канал переподключается и команда отправляется снова — до maxAttempts попыток.
        // Исключения не выбрасываются в основной сценарий взвешивания.
        private async Task<bool> TrySendCaptureCommandAsync(string command, int maxAttempts = 3)
        {
            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    // Соединения нет (канал ещё не подключён или был потерян) —
                    // восстанавливаем его перед отправкой, иначе отправлять некуда.
                    if (!_commandTcpService.ServerConnected)
                    {
                        await ConnectCommandChannelAsync(showErrorMessage: false);
                    }

                    if (await _commandTcpService.SendMessageAsync(command))
                    {
                        // Запоминаем применённую команду: после переподключения
                        // канала её нужно будет повторить.
                        _lastCaptureCommand = command;

                        _logger.LogInformation(
                            "Команда {Command} отправлена по каналу команд (порт 5005), попытка {Attempt}.",
                            command,
                            attempt);

                        return true;
                    }

                    _logger.LogWarning(
                        "Не удалось отправить команду {Command} по каналу команд (порт 5005), попытка {Attempt} из {MaxAttempts}.",
                        command,
                        attempt,
                        maxAttempts);
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Ошибка отправки команды {Command} по каналу команд (порт 5005), попытка {Attempt} из {MaxAttempts}.",
                        command,
                        attempt,
                        maxAttempts);
                }

                // Перед следующей попыткой даём каналу время восстановиться.
                if (attempt < maxAttempts)
                {
                    await Task.Delay(CommandChannelReconnectDelayMs);
                }
            }

            // Все попытки исчерпаны — сообщаем пользователю, но взвешивание не прерываем.
            InvokeOnUiThread(() => MessageBox.Show(
                $"Не удалось отправить серверу команду {command} после {maxAttempts} попыток.",
                "Ошибка отправки",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning));

            return false;
        }

        // Отправляет завершающую команду камеры (EndCapture\StopRecognitionWagon) в фоне и закрывает канал команд.
        // Вызывается БЕЗ await при окончании взвешивания, поэтому не задерживает
        // ни интерфейс, ни другие процессы: даже если порт 5005 отвалился,
        // пользователь сразу видит завершённое взвешивание.
        // Число попыток ограничено, переподключений нет. Если команду отправить
        // не удалось — только запись в лог, затем отключение от 5005.
        // session — номер взвешивания: если за это время начали новое,
        // задача считается устаревшей и не трогает уже новый канал команд.
        private async Task FinishCommandChannelAsync(string command, int session)
        {
            bool sent = false;

            try
            {
                // Ограниченное число попыток отправки.
                for (int attempt = 1; attempt <= FinalCaptureCommandAttempts; attempt++)
                {
                    // Началось новое взвешивание — старую команду не отправляем.
                    if (Volatile.Read(ref _weighingSession) != session)
                    {
                        return;
                    }

                    try
                    {
                        // WaitAsync защищает от бесконечного цикла повторов внутри
                        // SendMessageAsync, если сокет «наполовину живой».
                        sent = await _commandTcpService.SendMessageAsync(command)
                            .WaitAsync(TimeSpan.FromMilliseconds(FinalCaptureCommandTimeoutMs));

                        if (sent)
                        {
                            _logger.LogInformation(
                                "Завершающая команда {Command} отправлена по каналу команд (порт 5005), попытка {Attempt}.",
                                command,
                                attempt);

                            break;
                        }

                        _logger.LogWarning(
                            "Не удалось отправить завершающую команду {Command} по каналу команд (порт 5005), попытка {Attempt} из {MaxAttempts}.",
                            command,
                            attempt,
                            FinalCaptureCommandAttempts);
                    }
                    catch (TimeoutException)
                    {
                        _logger.LogWarning(
                            "Канал команд (порт 5005) не подтвердил отправку команды {Command} за {Timeout} мс, попытка {Attempt} из {MaxAttempts}.",
                            command,
                            FinalCaptureCommandTimeoutMs,
                            attempt,
                            FinalCaptureCommandAttempts);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(
                            ex,
                            "Ошибка отправки завершающей команды {Command} по каналу команд (порт 5005), попытка {Attempt} из {MaxAttempts}.",
                            command,
                            attempt,
                            FinalCaptureCommandAttempts);
                    }

                    // Небольшая пауза перед следующей попыткой.
                    if (attempt < FinalCaptureCommandAttempts)
                    {
                        await Task.Delay(FinalCaptureCommandDelayMs);
                    }
                }

                if (!sent)
                {
                    // Команду отправить не удалось — только лог, без окон.
                    _logger.LogWarning(
                        "Завершающая команда {Command} не отправлена по каналу команд (порт 5005) после {MaxAttempts} попыток.",
                        command,
                        FinalCaptureCommandAttempts);
                }
            }
            finally
            {
                // Отключаемся от 5005 только если это всё ещё то же взвешивание.
                if (Volatile.Read(ref _weighingSession) == session)
                {
                    // Повторять команду при возможных переподключениях больше не нужно.
                    _lastCaptureCommand = null;

                    try
                    {
                        await _commandTcpService.DisconnectAsync();

                        _logger.LogInformation(
                            "Канал команд (порт 5005) отключён после завершения взвешивания.");
                    }
                    catch (Exception ex)
                    {
                        // Отключение в фоне не должно порождать необработанных исключений.
                        _logger.LogWarning(
                            ex,
                            "Ошибка отключения канала команд (порт 5005) после завершения взвешивания.");
                    }
                }
            }
        }

        // Отдельное переподключение канала команд (порт 5005), независимое от канала веса.
        // Вызывается из события ConnectionError этого канала и из таймера проверки живости.
        // Своё подключение, свой флаг и свой цикл повторов: обрыв 5005 не трогает 5002,
        // а обрыв 5002 не мешает восстановить 5005.
        private async void OnCommandConnectionError(Exception ex)
        {
            _logger.LogWarning(ex, "Потеряна связь по каналу команд (порт 5005).");

            //Ответ на уже отправленную команду CapturePhoto по разорванному
            //соединению не придёт — не ждём его до таймаута.
            FailPendingCapturePhoto();

            // Канал команд нужен только при включённой камере и активном взвешивании.
            if (_isClosing
                || !_isWeighingActive
                || !(_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
                || Interlocked.Exchange(ref _commandReconnectInProgress, 1) != 0)
            {
                return;
            }

            try
            {
                // Повторяем попытки, пока канал не восстановлен и взвешивание активно.
                while (!_isClosing && _isWeighingActive)
                {
                    try
                    {
                        if (_commandTcpService.ServerConnected)
                        {
                            break;
                        }

                        // Закрываем остатки старого соединения перед новой попыткой.
                        await _commandTcpService.DisconnectAsync();
                        await Task.Delay(CommandChannelReconnectDelayMs);

                        if (_isClosing || !_isWeighingActive)
                        {
                            break;
                        }

                        await _commandTcpService.ConnectAsync(5005);
                        _logger.LogInformation(
                            "Канал команд (порт 5005) переподключён.");

                        // Восстанавливаем состояние камеры на сервере: без повторной
                        // команды сервер может остаться в состоянии «захват остановлен».
                        if (!string.IsNullOrEmpty(_lastCaptureCommand)
                            && _isWeighingActive
                            && !_isClosing)
                        {
                            await TrySendCaptureCommandAsync(_lastCaptureCommand);
                        }

                        break;
                    }
                    catch (Exception reconnectEx)
                    {
                        _logger.LogWarning(
                            reconnectEx,
                            "Не удалось переподключиться к каналу команд (порт 5005). Повтор через {Delay} мс.",
                            CommandChannelReconnectDelayMs);

                        await Task.Delay(CommandChannelReconnectDelayMs);
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _commandReconnectInProgress, 0);
            }
        }

        // Периодическая проверка канала команд (порт 5005).
        // Данные по этому порту могут не приходить часами, поэтому судить о связи
        // по приёму сообщений нельзя (в отличие от канала веса, где есть таймаут).
        // Проверяем сам сокет: если соединение разорвано — запускаем переподключение.
        private void CommandChannelTimer_Tick(object? sender, EventArgs e)
        {
            if (_isClosing || !_isWeighingActive || !(_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo))
            {
                return;
            }

            // Сокет ещё жив — ничего не делаем: отсутствие данных для 5005 нормально.
            if (_commandTcpService.IsConnectionAlive())
            {
                return;
            }

            _logger.LogWarning(
                "Проверка канала команд (порт 5005): соединение потеряно, запускаем переподключение.");

            // Переиспользуем тот же обработчик, что и при обрыве, обнаруженном при чтении.
            OnCommandConnectionError(
                new IOException("Канал команд (порт 5005): соединение потеряно."));
        }

        // Отправляет серверу JSON-команду CapturePhoto и ждёт ответ с тем же requestId.
        // Возвращает ответ сервера или null, если команду отправить не удалось
        // либо ответ не пришёл за отведённое время.
        private async Task<CapturePhotoResponseDto?> RequestCapturePhotoAsync()
        {
            //requestId создаётся для каждого запроса: по нему сервер и клиент
            //понимают, что ответ относится именно к этой команде.
            string requestId = Guid.NewGuid().ToString();

            var completion = new TaskCompletionSource<CapturePhotoResponseDto>(
                TaskCreationOptions.RunContinuationsAsynchronously);

            lock (_capturePhotoLock)
            {
                _pendingCapturePhoto = completion;
                _pendingCapturePhotoRequestId = requestId;
            }

            try
            {
                //Проверяем не только флаг, но и сам сокет: соединение могло
                //пропасть без получения ошибки чтения.
                if (!_commandTcpService.IsConnectionAlive())
                {
                    await _commandTcpService.DisconnectAsync();
                }

                if (!_commandTcpService.ServerConnected)
                {
                    await ConnectCommandChannelAsync(showErrorMessage: false);
                }

                var request = new CapturePhotoRequestDto
                {
                    command = "CapturePhoto",
                    requestId = requestId
                };

                //Сериализуем в JSON. SendMessageAsync добавляет "\n" — разделитель
                //строк, по которому сервер читает сообщение.
                string json = JsonSerializer.Serialize(request);

                bool sent = await _commandTcpService.SendMessageAsync(json)
                    .WaitAsync(TimeSpan.FromMilliseconds(CapturePhotoSendTimeoutMs));

                if (!sent)
                {
                    _logger.LogWarning(
                        "Не удалось отправить команду CapturePhoto (requestId: {RequestId}).",
                        requestId);

                    return null;
                }

                _logger.LogInformation(
                    "Команда CapturePhoto отправлена (requestId: {RequestId}).",
                    requestId);

                return await completion.Task.WaitAsync(
                    TimeSpan.FromMilliseconds(CapturePhotoResponseTimeoutMs));
            }
            catch (TaskCanceledException)
            {
                _logger.LogWarning(
                    "Ожидание ответа на команду CapturePhoto прервано: соединение потеряно (requestId: {RequestId}).",
                    requestId);

                return null;
            }
            catch (TimeoutException)
            {
                _logger.LogWarning(
                    "Сервер не ответил на команду CapturePhoto за {Timeout} мс (requestId: {RequestId}).",
                    CapturePhotoResponseTimeoutMs,
                    requestId);

                return null;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Ошибка при отправке команды CapturePhoto (requestId: {RequestId}).",
                    requestId);

                return null;
            }
            finally
            {
                //Снимаем ожидание, если оно ещё не завершено ответом сервера.
                lock (_capturePhotoLock)
                {
                    if (_pendingCapturePhoto == completion)
                    {
                        _pendingCapturePhoto = null;
                        _pendingCapturePhotoRequestId = null;
                    }
                }
            }
        }

        // Пытается разобрать сообщение канала команд как ответ на запрос с requestId.
        // Возвращает true, если сообщение является таким ответом (его не нужно
        // показывать пользователю как есть). Ожидающую команду завершает, только
        // если requestId совпадает с текущим запросом.
        private bool TryHandleCapturePhotoResponse(string message)
        {
            //Ответ сервера — JSON-объект; остальные сообщения обрабатываем как раньше.
            if (!message.TrimStart().StartsWith('{'))
            {
                return false;
            }

            CapturePhotoResponseDto? response;

            try
            {
                response = JsonSerializer.Deserialize<CapturePhotoResponseDto>(
                    message,
                    CameraJsonOptions);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Получено сообщение канала команд с некорректным JSON: {Message}",
                    message);

                return false;
            }

            //Ответ без requestId нельзя сопоставить с запросом.
            if (response is null || string.IsNullOrWhiteSpace(response.requestId))
            {
                return false;
            }

            TaskCompletionSource<CapturePhotoResponseDto>? completion = null;

            lock (_capturePhotoLock)
            {
                if (_pendingCapturePhoto is not null
                    && _pendingCapturePhotoRequestId == response.requestId)
                {
                    completion = _pendingCapturePhoto;
                    _pendingCapturePhoto = null;
                    _pendingCapturePhotoRequestId = null;
                }
            }

            if (completion is null)
            {
                //Ответ на чужой или уже завершённый запрос — ожидание не трогаем.
                _logger.LogWarning(
                    "Получен ответ на CapturePhoto с неизвестным requestId: {RequestId}. Ответ проигнорирован.",
                    response.requestId);

                return true;
            }

            _logger.LogInformation(
                "Получен ответ на CapturePhoto (requestId: {RequestId}, success: {Success}, fileName: {FileName}).",
                response.requestId,
                response.success,
                response.fileName);

            completion.TrySetResult(response);
            return true;
        }

        // Прерывает ожидание ответа на CapturePhoto (например, при обрыве связи).
        private void FailPendingCapturePhoto()
        {
            TaskCompletionSource<CapturePhotoResponseDto>? completion;

            lock (_capturePhotoLock)
            {
                completion = _pendingCapturePhoto;
                _pendingCapturePhoto = null;
                _pendingCapturePhotoRequestId = null;
            }

            completion?.TrySetCanceled();
        }

        // Обрабатывает данные, принятые сервером по каналу команд (порт 5005).
        // Ответ CapturePhoto передаётся ожидающей команде, а отдельное сообщение
        // с именем видео сохраняется до нажатия кнопки сохранения взвешивания.
        private void OnCommandMessageReceived(string message)
        {
            if (TryHandleCapturePhotoResponse(message))
            {
                return;
            }

            InvokeOnUiThread(() =>
            fileNameVideo = message.Replace("VideoFile:", "").Trim()
            );
        }

        //получение значения с весов
        //private async Task ReceiveMessagesAsync(CancellationToken token)
        //{
        //    byte[] buffer = new byte[4096];

        //    try
        //    {
        //        while (!token.IsCancellationRequested)
        //        {
        //            int count = await _stream.ReadAsync(buffer, 0, buffer.Length, token);

        //            if (count == 0)
        //                break;

        //            string message = Encoding.UTF8.GetString(buffer, 0, count);

        //            string[] parts = message.Split(';');
        //            for (int i = 0; i < 4; i++)
        //            {
        //                cartSideWeights[i] = double.Parse(parts[i]) / 1000;
        //            }
        //            lblPlatform1Left.Text = "Платформа 1 левый борт: " + cartSideWeights[0].ToString("F2") + " Т.";
        //            lblPlatform1Right.Text = "Платформа 1 правый борт: "+cartSideWeights[1].ToString("F2")+" Т.";
        //            lblPlatform2Left.Text = "Платформа 2 левый борт: " + cartSideWeights[2].ToString("F2") + " Т.";
        //            lblPlatform2Right.Text = "Платформа 2 правый борт: " + cartSideWeights[3].ToString("F2") + " Т.";
        //            //вызов метода по вывода значения на табло
        //            _ = DisplayingValue(cartSideWeights.Sum());
        //            stable(cartSideWeights.Sum());
        //           //AddPoint(cartSideWeights[0]);
        //            //BeginInvoke(() =>
        //            //{
        //            //    listBox1.Items.Add(message);
        //            //    // либо:
        //            //    // textBox1.AppendText(message + Environment.NewLine);
        //            //});
        //        }
        //    }
        //    //сервер разорвал соединение
        //    catch (IOException ex)
        //    {
        //        MessageBox.Show("Ошибка: " + ex.Message, "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error);
        //        _logger.LogError(ex, "Ошибка ввода-вывода. Сервер разорвал соединение");
        //    }
        //    //ошибка потока/работа с закрытым потоком, обьектом которго больше нет
        //    catch (ObjectDisposedException ex)
        //    {
        //        _logger.LogError(ex, "Попытка считывания закрытого потока");
        //    }
        //    //ошибка сокета
        //    catch (SocketException ex)
        //    {
        //        MessageBox.Show("Ошибка", $"Ошибка сокета: {ex.SocketErrorCode}", MessageBoxButtons.OK, MessageBoxIcon.Error);
        //        _logger.LogError(ex, "Ошибка сокета");
        //    }
        //    catch (OperationCanceledException)
        //    {
        //    }
        //    catch (Exception ex)
        //    {
        //        BeginInvoke(() =>
        //        {
        //            //MessageBox.Show(ex.Message);
        //        });
        //        _logger.LogError("Ошибка: " + ex.Message.ToString());
        //    }
        //}
        //private async Task CreateGraphAsync(double coordinatePoint)
        //{ 

        //}

        // Показывает ошибку соединения и выполняет ограниченное переподключение,
        // пока форма открыта и взвешивание остаётся активным.
        private async void OnConnectionError(Exception ex)
        {
            if (_isClosing || !_isWeighingActive || Interlocked.Exchange(ref _reconnectInProgress, 1) != 0)
            {
                return;
            }

            InvokeOnUiThread(() =>
            {
                graphTimer.Stop();
                //btnSaveWeight.Enabled = false;
                //btnWeighing.Text = "Начать взвешивание";

                MessageBox.Show(
                    ex.Message + ". Пытаемся переподключиться",
                    "Ошибка сервера",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            });
            InvokeOnUiThread(() => lblConnectScale.BackColor = Color.Red);
            try
            {
                //переподключение к серверу
                while (!_isClosing && _isWeighingActive)
                {
                    try
                    {
                        if (!_isClosing && _isWeighingActive && !_tcpService.ServerConnected)
                        {
                            await _tcpService.DisconnectAsync();

                            await Task.Delay(5000);

                            if (_isClosing || !_isWeighingActive)
                            {
                                break;
                            }

                            await _tcpService.ConnectAsync(5002);

                            InvokeOnUiThread(() =>
                            {
                                graphTimer.Start();
                                lblConnectScale.BackColor = Color.Green;
                                //btnSaveWeight.Enabled = true;
                            });
                            break;
                        }

                        break;
                    }
                    catch (Exception reconnectEx)
                    {
                        InvokeOnUiThread(() => lblConnectScale.BackColor = Color.Red);
                        _logger.LogWarning(reconnectEx,
                            "Не удалось подключиться. Повтор через 5 секунд.");

                        await Task.Delay(5000);
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _reconnectInProgress, 0);
            }
        }
        // Принимает сообщения TCP-сервиса и передаёт их обработку в UI-поток.
        private void ProcessMessage(string message)
        {
            InvokeOnUiThread(() => ProcessMessageOnUiThread(message));
        }

        // Проверяет сообщение, обновляет текущие веса, подписи, табло и стабильность.
        private void ProcessMessageOnUiThread(string message)
        {
            try
            {
                bool connectScales = ConnectionScalesCheck(message);
                if (connectScales == false)
                {
                    return;
                }
                //Console.WriteLine("мы находится в событии");
                string[] parts = message.Split(';');

                //Сообщение принимается только при полном совпадении количества
                //значений и ожидаемого количества платформ. Например, при GraphsCount = 6
                //корректным будет сообщение вида "43;54;76;34;65;76".
                if (serverWeights.Length == parts.Length)
                {
                    //Сначала сохраняем все значения сервера в исходном порядке.
                    //Деление на 1000 переводит значение из единиц сервера в тонны.
                    decimal[] parsedWeights = new decimal[serverWeights.Length];
                    for (int i = 0; i < serverWeights.Length; i++)
                    {
                        if (!decimal.TryParse(parts[i], NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
                        {
                            _logger.LogWarning("Получено некорректное значение веса: {Value}", parts[i]);
                            return;
                        }

                        parsedWeights[i] = value / 1000m;
                    }

                    Array.Copy(parsedWeights, serverWeights, serverWeights.Length);

                    //Получаем индексы четырёх значений, которые должны отображаться
                    //в текущем режиме, и переносим их в массив данных формы.
                    int[] displayedIndexes = GetDisplayedIndexes();
                    for (int i = 0; i < cartSideWeights.Length; i++)
                    {
                        cartSideWeights[i] = serverWeights[displayedIndexes[i]];
                    }

                    if (cartSideWeights.Length > 3)
                    {
                        lblPlatform1Left.Text = $"Платформа 1 левый борт: {cartSideWeights[0]:F2} Т.";
                        lblPlatform1Right.Text = $"Платформа 1 правый борт: {cartSideWeights[1]:F2} Т.";
                        lblPlatform2Left.Text = $"Платформа 2 левый борт: {cartSideWeights[2]:F2} Т.";
                        lblPlatform2Right.Text = $"Платформа 2 правый борт: {cartSideWeights[3]:F2} Т.";
                    }
                    else
                    {
                        if (cartSideWeights.Length > 0)
                        {
                            lblPlatform1Left.Text = $"Платформа 1: {cartSideWeights[0]:F2} Т.";
                        }
                        if (cartSideWeights.Length > 1)
                        {
                            lblPlatform1Right.Text = $"Платформа 2: {cartSideWeights[1]:F2} Т.";
                        }
                        if (cartSideWeights.Length > 2)
                        {
                            lblPlatform2Left.Text = $"Платформа 3: {cartSideWeights[2]:F2} Т.";
                        }
                    }
                    //вызов метода по вывода значения на табло
                    _ = DisplayingValue(cartSideWeights.Sum());
                    stable(cartSideWeights.Sum());
                }
            }
            catch (FormatException ex)
            {
                _logger.LogWarning(ex, "Некорректный формат данных");
            }
            catch (IndexOutOfRangeException ex)
            {
                _logger.LogWarning(ex, "Получено неполное сообщение");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка обработки сообщения");
            }

            //AddPoint(cartSideWeights[0]);
            //BeginInvoke(() =>
            //{
            //    listBox1.Items.Add(message);
            //    // либо:
            //    // textBox1.AppendText(message + Environment.NewLine);
            //});
        }


        // Проверяет, удерживается ли общий вес в допустимом диапазоне стабильности.
        private void stable(decimal data)
        {
            for (int i = 0; i < stableWeight.Length; i++)
            {
                if (Math.Abs(stableWeight[i] - data) <= 0.100m)
                {
                    if (stableWeight.Length - 1 == i)
                    {
                        pictureBoxStabilityTrue.Visible = true;
                        pictureBoxStabilityFalse.Visible = false;
                    }
                }
                else
                {
                    pictureBoxStabilityTrue.Visible = false;
                    pictureBoxStabilityFalse.Visible = true;
                    stableWeight[i] = data;
                    break;
                }
            }
        }
        // Проверяет введённые данные и сохраняет результат взвешивания в базу данных.
        private async void btnSaveWeight_Click(object sender, EventArgs e)
        {
            btnSaveWeight.Enabled = false;
            if (comboBoxVagonNumber.Text.Length != 8)
            {
                MessageBox.Show("Перед сохранением введите корректный номер вагона", "Предупреждение", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnSaveWeight.Enabled = true;
                return;
            }
            //проверка на стабильность веса перед сохранением
            if (pictureBoxStabilityFalse.Visible == true && pictureBoxStabilityTrue.Visible == false)
            {
                MessageBox.Show("Перед сохранением дождитесь, чтобы вес был стабилен", "Предупреждение", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnSaveWeight.Enabled = true;
                return;
            }

            if (cBoxTypeWeighing.Text == "Тара")
            {
                TareWeight = cartSideWeights.Sum();
                GrossWeight = 0;
            }
            else if (cBoxTypeWeighing.Text == "Брутто")
            {
                GrossWeight = cartSideWeights.Sum();
                TareWeight = 0;
            }
            else
            {
                MessageBox.Show("Выберите тип взвешивания", "Предупреждение", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnSaveWeight.Enabled = true;
                return;
            }
            //проверка и преобразования поля в decimal для записи в модель
            if (string.IsNullOrWhiteSpace(textBoxInvoiceWeighing.Text))
            {
                InvoiceWeighing = null;
            }
            else
            {
                string text = textBoxInvoiceWeighing.Text.Trim().Replace(',', '.');

                if (decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal value))
                {
                    InvoiceWeighing = value;
                }
                else
                {
                    MessageBox.Show("Введите корректное значение веса по накладной", "Предупреждение", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    btnSaveWeight.Enabled = true;
                    return;
                }
                //проверка поля грузоподьемности
                //string textLoadCapacity = txtLoadCapacity.Text.Trim()
                //    .Replace('.', ',');
                //if (!decimal.TryParse(textLoadCapacity.Trim(), out LoadCapacity))
                //{
                //    MessageBox.Show("Введите корректное значение грузоподъёмности");
                //    return;
                //}
            }
            //проверка поля грузоподьемности
            string textLoadCapacity = txtLoadCapacity.Text.Trim()
                .Replace('.', ',');
            if (string.IsNullOrWhiteSpace(textLoadCapacity))
            {
                LoadCapacity = 0;
            }
            else if (!decimal.TryParse(textLoadCapacity.Trim(), out LoadCapacity))
            {
                MessageBox.Show("Введите корректное значение грузоподъёмности", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnSaveWeight.Enabled = true;
                return;
            }
            // После проверки полей запрашиваем фотофиксацию у сервера.
            // Ответ содержит имя фотографии, которое будет записано в MediaWeighings.
            // Ошибка запроса не отменяет сохранение самого взвешивания.
            if (_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
            {
                CapturePhotoResponseDto? photoResponse = await RequestCapturePhotoAsync();

                if (photoResponse is null)
                {
                    MessageBox.Show("Сервер не ответил на запрос фотофиксации взвешивания", "Ошибка фотофиксации", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else if (!photoResponse.success)
                {
                    MessageBox.Show("Сервер не смог выполнить фотофиксацию взвешивания", "Ошибка фотофиксации", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else
                {
                    //MessageBox.Show($"Фотофиксация выполнена. Файл: {photoResponse.fileName}", "Фотофиксация", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    fileNamePhoto = photoResponse.fileName;
                }
            }
            //ссоздание квитанции
            var resultsaveReceipt = await _staticWeighingService.saveReceiptAsync(IdReceipt, "Статическое взвешивание", _currentUserService.CurrentUser.Name);
            //проверка на создание квитанции
            if (resultsaveReceipt.Success == false)
            {
                MessageBox.Show($"Квитанция не была создана, причина: {resultsaveReceipt.Message}", "Ошибка", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                btnSaveWeight.Enabled = true;
                return;
            }
            for (int i = 0; i < cartSideWeights.Length; i++)
            {
                cartAxesWeightsList[i] = cartSideWeights[i];
            }
            WeighingDto dto = new WeighingDto
            {
                Platform1Left = cartAxesWeightsList[0],
                Platform1Right = cartAxesWeightsList[1],
                Platform2Left = cartAxesWeightsList[2],
                Platform2Right = cartAxesWeightsList[3],
                VagonNumber = comboBoxVagonNumber.Text,
                TareWeight = TareWeight,
                GrossWeight = GrossWeight,
                TypeWeighing = cBoxTypeWeighing.Text,
                LoadCapacity = LoadCapacity,
                Shipper = textBoxShipper.Text,
                Сonsignee = textBoxСonsignee.Text,
                Сargo = textBoxСargo.Text,
                InvoiceNumber = textBoxInvoiceNumber.Text,
                InvoiceDataTime = dateTimePickerInvoice.Value,
                InvoiceWeighing = InvoiceWeighing,
                IdReceipt = IdReceipt
            };
            //Для 3-х платформенных
            if (CountPlatform == 3)
            {
                dto.Platform1Left = cartAxesWeightsList[0];
                dto.Platform1Right = 0;
                dto.Platform2Left = cartAxesWeightsList[1];
                dto.Platform2Right = cartAxesWeightsList[2];
            }
            var result = await _staticWeighingService.saveWeighingAsync(dto);
            // Сначала сохраняем Weighing, потому что MediaWeighing содержит его внешний ключ.
            if (result.Success == false)
            {
                MessageBox.Show("Данные взвешивания не были сохранены в БД. Причина: " + result.Message, "Возникла ошибки при сохранении в БД", MessageBoxButtons.OK, MessageBoxIcon.Error);
                btnSaveWeight.Enabled = true;
            }
            else
            {
                // После успешного сохранения номер больше не должен оставаться
                // выбранным для следующего статического взвешивания.
                comboBoxVagonNumber.Items.Clear();
                comboBoxVagonNumber.Text = string.Empty;
                txtLoadCapacity.Clear();

                if (_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
                {
                    // Используем Id только что созданного Weighing, чтобы связать с ним фото и видео.
                    // Путь задаётся внутри PhotofixationService и сейчас равен "моя папка".
                    var mediaResult = await _photofixationService.SaveAsync(
                        result.Data!,
                        fileNamePhoto,
                        fileNameVideo);

                    if (!mediaResult.Success)
                    {
                        MessageBox.Show(
                            "Данные взвешивания сохранены, но фотофиксация не была сохранена в БД. Причина: " + mediaResult.Message,
                            "Ошибка сохранения фотофиксации",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                    else
                    {
                        MessageBox.Show("Данные и фотофиксация успешно сохранены в БД", "Данные сохранены", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }

                    btnSaveWeight.Enabled = true;
                }
                else
                {
                    MessageBox.Show("Данные успешно сохранены в БД", "Данные сохранены", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    btnSaveWeight.Enabled = true;
                }
            }
        }
        // Добавляет новое значение в историю графика и обновляет его отображение.
        private void AddPoint(int indexObject, decimal value)
        {
            //foreach (var plot in plots)
            //{
            if (values[indexObject].Count == 300)
                values[indexObject].Dequeue();

            values[indexObject].Enqueue(value);

            plots[indexObject].Plot.Clear();
            plots[indexObject].Plot.Add.Signal(values[indexObject].ToArray());

            plots[indexObject].Plot.Axes.SetLimits(
                left: 0,
                right: values[indexObject].Count - 1);

            plots[indexObject].Plot.Axes.AutoScaleY();

            plots[indexObject].Refresh();
            //plot.Plot.Clear();
            //plot.Refresh();
            //}

        }
        // Не позволяет закрыть форму во время активного взвешивания.
        private void Form1_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!btnWeighing.Text.Equals("Начать взвешивание", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(
                "Сначала закончите взвешивание!",
                "Предупреждение",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

                e.Cancel = true;
                return;
            }

            _isClosing = true;
            _isWeighingActive = false;
            //останавливаем проверку канала команд, чтобы таймер не сработал после закрытия
            commandChannelTimer.Stop();
        }
        // Преобразует общий вес в изображения и выводит их на табло.
        private async Task DisplayingValue(decimal sumeWeight)
        {
            var ListValuesImage = await _staticWeighingService.GetImageWeighingAsync(sumeWeight);
            for (int i = 0; ListValuesImage.Count > i; i++)
            {
                if (pictureBoxesList.Count - 1 >= i)
                {
                    pictureBoxesList[i].Image = ListValuesImage[i];
                }

            }
        }
        // Периодически добавляет текущие значения бортов на графики.
        private void GraphTimer_Tick(object? sender, EventArgs e)
        {
            for (int i = 0; i < cartSideWeights.Length; i++)
            {
                AddPoint(i, cartSideWeights[i]);
            }
            //AddPoint(0, cartSideWeights[0]);
            //AddPoint(1, cartSideWeights[1]);
            //AddPoint(2, cartSideWeights[2]);
            //AddPoint(3, cartSideWeights[3]);
        }

        private void label10_Click(object sender, EventArgs e)
        {

        }
        // Обрабатывает служебный статус соединения весов, полученный от сервера.
        private bool ConnectionScalesCheck(string data)
        {
            string[] parts = data.Split(';');
            for (int i = 0; parts.Length > i; i++)
            {
                //проверка на то, что сервер прислал, что соединения с весами нет - обозначаем это
                if (parts[i] == "OFFLINE")
                {
                    //выводим, что соединение нет
                    lblConnectScale.BackColor = Color.Red;
                    btnSaveWeight.Enabled = false;
                    return false;
                }
            }
            //выводим, что соединение есть
            lblConnectScale.BackColor = Color.Green;
            btnSaveWeight.Enabled = true;
            return true;
        }
        // Фильтрует список вагонов по уже введённому префиксу номера.
        private void comboBoxVagonNumber_DropDown(object sender, EventArgs e)
        {
            // При открытии списка показываем вагоны, соответствующие уже введённому префиксу.
            FilterWagonNumbers(false);
        }

        // Фильтрует список вагонов после каждого введённого символа.
        private void comboBoxVagonNumber_TextUpdate(object sender, EventArgs e)
        {
            // После ввода цифры обновляем элементы и оставляем список открытым.
            FilterWagonNumbers(true);
        }

        private void FilterWagonNumbers(bool openDropDown)
        {
            // Справочник может быть ещё не загружен, а повторный вызов приводит к рекурсии.
            if (ReferenceWagonList == null || _isFilteringWagonNumbers)
                return;

            _isFilteringWagonNumbers = true;
            try
            {
                // Сохраняем текст и позицию курсора, потому что очистка Items может их изменить.
                string searchText = comboBoxVagonNumber.Text;
                int selectionStart = comboBoxVagonNumber.SelectionStart;

                // Оставляем только номера вагонов, начинающиеся с введённого текста.
                var filteredWagons = ReferenceWagonList
                    .Where(x => x.WagonNumber.StartsWith(searchText, StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.WagonNumber)
                    .ToArray();

                // Обновляем список одной операцией, чтобы не показывать промежуточное состояние.
                comboBoxVagonNumber.BeginUpdate();
                try
                {
                    comboBoxVagonNumber.Items.Clear();
                    comboBoxVagonNumber.Items.AddRange(filteredWagons);
                    comboBoxVagonNumber.Text = searchText;
                    comboBoxVagonNumber.SelectionStart = Math.Min(selectionStart, searchText.Length);
                    comboBoxVagonNumber.SelectionLength = 0;
                }
                finally
                {
                    comboBoxVagonNumber.EndUpdate();
                }

                // При вводе текста раскрываем отфильтрованный список без повторного открытия.
                if (openDropDown && !comboBoxVagonNumber.DroppedDown)
                    comboBoxVagonNumber.DroppedDown = true;
            }
            finally
            {
                // Разрешаем следующую фильтрацию после полного завершения текущей.
                _isFilteringWagonNumbers = false;
            }
        }
        // Показывает грузоподъёмность выбранного вагона.
        private void comboBoxVagonNumber_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (ReferenceWagonList == null)
                return;

            string selectedWagonNumber = comboBoxVagonNumber.Text;

            var wagon = ReferenceWagonList
                .FirstOrDefault(x => x.WagonNumber == selectedWagonNumber);

            if (wagon != null)
            {
                txtLoadCapacity.Text = wagon.LoadCapacity.ToString("0.##");
            }
            else
            {
                txtLoadCapacity.Clear();
            }
        }
        private void lblPlatform1Right_Click(object sender, EventArgs e)
        {

        }

        // Переключает набор платформ для шестизначного сообщения сервера.
        private async void btnSwitchingPlatform_Click(object sender, EventArgs e)
        {
            //Переключение режимов имеет смысл только для сообщения из шести значений.
            //Для других конфигураций количество отображаемых графиков не меняется.
            if (serverWeights.Length != 6)
            {
                return;
            }

            //Меняем режим на противоположный и синхронно обновляем подпись кнопки.
            isExtendedLengthMode = !isExtendedLengthMode;
            btnSwitchingPlatform.Text = isExtendedLengthMode
                ? "Удлиненная длина вагона"
                : "Стандартная длина вагона";

            // При активном соединении передаём на сервер текущее состояние длины вагона.
            if (_tcpService.ServerConnected)
            {
                await _tcpService.SendMessageAsync(isExtendedLengthMode ? "1" : "0");
            }

            //Сразу обновляем четыре отображаемых значения из уже полученного
            //сообщения сервера. Ожидание следующего сообщения не требуется.
            int[] displayedIndexes = GetDisplayedIndexes();
            for (int i = 0; i < cartSideWeights.Length; i++)
            {
                cartSideWeights[i] = serverWeights[displayedIndexes[i]];
            }

            //После смены платформы ранее накопленная стабильность больше
            //не относится к новому набору данных, поэтому начинаем проверку заново.
            stableWeight = new decimal[100];
            pictureBoxStabilityTrue.Visible = false;
            pictureBoxStabilityFalse.Visible = true;

            //Графики 3 и 4 являются нижними графиками формы.
            //Их история удаляется, после чего в каждый добавляется одна нулевая точка,
            //чтобы пользователь сразу видел обнуление, не дожидаясь тика таймера.
            for (int i = 2; i < values.Length; i++)
            {
                values[i].Clear();
                plots[i].Plot.Clear();
                plots[i].Plot.Add.Signal(new[] { 0d });
                plots[i].Plot.Axes.SetLimits(left: 0, right: 0);
                plots[i].Plot.Axes.AutoScaleY();
                plots[i].Refresh();
                cartSideWeights[i] = 0;
            }

            UpdateDisplayedLabels();
        }

        // Возвращает индексы серверных значений для текущего режима длины вагона.
        private int[] GetDisplayedIndexes()
        {
            //Первые два значения относятся к первой платформе и используются
            //в обоих режимах. Для стандартной длины берутся значения второй платформы
            //(2, 3), а для удлинённой — третьей платформы (4, 5).
            return isExtendedLengthMode && serverWeights.Length == 6
                ? new[] { 0, 1, 4, 5 }
                : new[] { 0, 1, 2, 3 };
        }

        // Обновляет подписи платформ после переключения режима отображения.
        private void UpdateDisplayedLabels()
        {
            //После переключения режима обновляем подписи теми же значениями,
            //которые используются для графиков и расчёта общего веса.
            if (cartSideWeights.Length > 3)
            {
                lblPlatform1Left.Text = $"Платформа 1 левый борт: {cartSideWeights[0]:F2} Т.";
                lblPlatform1Right.Text = $"Платформа 1 правый борт: {cartSideWeights[1]:F2} Т.";
                lblPlatform2Left.Text = $"Платформа 2 левый борт: {cartSideWeights[2]:F2} Т.";
                lblPlatform2Right.Text = $"Платформа 2 правый борт: {cartSideWeights[3]:F2} Т.";
            }
        }     
    }
}
