using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PromVesClient.DTO;
using PromVesClient.Models;
using PromVesClient.Service;
using PromVesClient.Service.StaticWeighingService;
using PromVesClient.Services;
using PromVesClient.Service.TcpService;

namespace PromVesClient
{
    public partial class DynamicWeighing : Form
    {
        // Сервис отвечает за подключение к серверу и получение сообщений по TCP.
        private readonly TcpService _tcpService;
        private readonly TcpService _commandTcpService;
        private readonly TcpService _recognitionTcpService;
        private readonly ILogger<DynamicWeighing> _logger;
        private readonly ReceiptPrintSettingsService _receiptPrintSettingsService;
        private readonly StaticWeighingService _staticWeighingService;
        private readonly PhotofixationService _photofixationService;
        private readonly CurrentUserService _currentUserService;
        //Таймер периодической проверки канала команд (порт 5005).
        //По этому порту данные могут не приходить очень долго, поэтому следить
        //за связью по приёму сообщений нельзя — проверяем само TCP-соединение.
        private readonly System.Windows.Forms.Timer commandChannelTimer = new();
        //Интервал проверки живости канала команд.
        private const int CommandChannelCheckIntervalMs = 30000;
        //Пауза между попытками переподключения канала команд.
        private const int CommandChannelReconnectDelayMs = 5000;
        // Время начала результатов, которые уже были обработаны в текущем сеансе.
        private readonly HashSet<DateTime> _knownResultStartTimes = new();

        // Результаты сервера сохраняются отдельно от таблицы для передачи весов датчиков при сохранении.
        private readonly List<RailcarWeightResultDto> _weighingResults = new();

        // Текст номера вагона хранится отдельно, потому что ComboBox не принимает
        // значения, которых нет в его Items.
        private readonly Dictionary<int, string> _vagonNumberTexts = new();

        // Не показывать пользователю ошибку, если соединение закрывается
        // после завершения динамического взвешивания.
        private bool _isFinishingWeighing;
        // Показывает, что пользователь запустил взвешивание и переподключение разрешено.
        private bool _isWeighingActive;
        // Не допускает запуск нескольких циклов переподключения одновременно.
        private int _reconnectInProgress;
        // Не допускает запуск нескольких циклов переподключения командного канала.
        private int _commandReconnectInProgress;
        // Гарантирует одно уведомление за один случай потери связи.
        private int _serverErrorShown;

        // Последняя успешно отправленная команда управления видеозахватом.
        // После переподключения командного канала она отправляется повторно.
        private string? _lastCaptureCommand;

        // Таймер проверки активности сервера.
        private readonly System.Windows.Forms.Timer _pingTimer = new();
        // Не допускает отправку нового Ping, пока предыдущая проверка ещё выполняется.
        private int _pingInProgress;
        // Ожидание ответа Pong от сервера на текущий Ping.
        private TaskCompletionSource<bool>? _pendingPong;

        // Интервал между проверками доступности сервера.
        private const int PingIntervalMs = 5000;
        // Максимальное время отправки Ping и ожидания ответа Pong.
        private const int PingTimeoutMs = 3000;

        // Настройки разбора JSON: сервер может отдавать свойства как в PascalCase,
        // так и в camelCase, а даты — в ISO 8601 или в старом формате.
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
            Converters = { new FlexibleDateTimeConverter() }
        };
        private volatile bool _isClosing;
        //название файла видео, если оно было создано при динамическом взвешивании
        private string? fileNameVideo;
        // Данные, полученные от сервиса распознавания по порту 5007
        // в рамках текущего динамического взвешивания.
        private readonly List<RecognitionData> _lastRecognitionData = new();
        //Настройки разбора JSON-ответов сервера (имена полей в ответе могут
        //отличаться регистром).
        private static readonly JsonSerializerOptions CameraJsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };
        //Ожидание ответа сервера на команду CapturePhoto (канал команд, порт 5005).
        //Ответ сопоставляется с запросом по requestId: сервер может прислать
        //ответ на устаревшую команду, и его нельзя принимать за текущий.
        private readonly object _capturePhotoLock = new();

        private TaskCompletionSource<CapturePhotoResponseDto>? _pendingCapturePhoto;
        private string? _pendingCapturePhotoRequestId;
        // Инициализирует форму и подписывает её на события TCP-сервиса.
        public DynamicWeighing(
            TcpService tcpService,
            ILogger<DynamicWeighing> logger,
            ReceiptPrintSettingsService receiptPrintSettingsService,
            StaticWeighingService staticWeighingService,
            PhotofixationService photofixationService,
            CurrentUserService currentUserService,
            [FromKeyedServices("CommandTcpService")] TcpService commandTcpService,
            [FromKeyedServices("RecognitionTcpService")] TcpService recognitionTcpService)
        {
            _tcpService = tcpService;
            _logger = logger;
            _receiptPrintSettingsService = receiptPrintSettingsService;
            _staticWeighingService = staticWeighingService;
            _photofixationService = photofixationService;
            _currentUserService = currentUserService;
            _commandTcpService = commandTcpService;
            _recognitionTcpService = recognitionTcpService;
            InitializeComponent();
            dataDynamicTable.EditingControlShowing += dataGridViewReceipts_EditingControlShowing;
            dataDynamicTable.CellValidating += dataGridViewReceipts_CellValidating;
            dataDynamicTable.CellPainting += dataDynamicTable_CellPainting;
            dataDynamicTable.DataError += dataDynamicTable_DataError;

            _tcpService.MessageReceived += OnMessageReceived;
            _tcpService.ConnectionError += OnConnectionError;
            _commandTcpService.MessageReceived += OnCommandMessageReceived;
            _commandTcpService.ConnectionError += OnCommandConnectionError;
            _recognitionTcpService.MessageReceived += OnRecognitionMessageReceived;
            _recognitionTcpService.ConnectionError += OnRecognitionConnectionError;
            FormClosing += DynamicWeighing_FormClosing;

            _pingTimer.Interval = PingIntervalMs;
            _pingTimer.Tick += PingTimer_Tick;
            commandChannelTimer.Interval = CommandChannelCheckIntervalMs;
            commandChannelTimer.Tick += CommandChannelTimer_Tick;
        }

        private void dataGridViewReceipts_CellContentClick(object sender, DataGridViewCellEventArgs e)
        {

        }

        // Разрешает ввод произвольного текста в ComboBox номера вагона.
        private void dataGridViewReceipts_EditingControlShowing(
            object sender,
            DataGridViewEditingControlShowingEventArgs e)
        {
            if (dataDynamicTable.CurrentCell?.OwningColumn.Name == "VagonNumber"
                && e.Control is ComboBox combo)
            {
                combo.DropDownStyle = ComboBoxStyle.DropDown;
                combo.Text = _vagonNumberTexts.TryGetValue(dataDynamicTable.CurrentCell.RowIndex, out string? savedValue)
                    ? savedValue
                    : Convert.ToString(dataDynamicTable.CurrentCell.Value) ?? string.Empty;

                // EditingControl переиспользуется таблицей, поэтому не допускаем
                // повторной подписки на событие изменения текста.
                combo.TextChanged -= VagonNumberCombo_TextChanged;
                combo.TextChanged += VagonNumberCombo_TextChanged;
            }
        }

        // Сохраняет текст сразу при вводе, не дожидаясь переключения на другой элемент.
        private void VagonNumberCombo_TextChanged(object? sender, EventArgs e)
        {
            if (sender is not ComboBox combo
                || dataDynamicTable.CurrentCell?.OwningColumn.Name != "VagonNumber")
            {
                return;
            }

            _vagonNumberTexts[dataDynamicTable.CurrentCell.RowIndex] = combo.Text;
        }

        // Сохраняет введённый текст в значении ячейки, не добавляя его в Items ComboBox.
        private void dataGridViewReceipts_CellValidating(
            object sender,
            DataGridViewCellValidatingEventArgs e)
        {
            if (e.RowIndex < 0
                || e.ColumnIndex < 0
                || dataDynamicTable.Columns[e.ColumnIndex].Name != "VagonNumber")
            {
                return;
            }

            string value = Convert.ToString(e.FormattedValue) ?? string.Empty;
            _vagonNumberTexts[e.RowIndex] = value;
            dataDynamicTable.Rows[e.RowIndex].Cells[e.ColumnIndex].Value = value;
        }

        // Отображает значение ячейки как обычный текст, даже если его нет в Items ComboBox.
        private void dataDynamicTable_CellPainting(object? sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0
                || e.ColumnIndex < 0
                || dataDynamicTable.Columns[e.ColumnIndex].Name != "VagonNumber")
            {
                return;
            }

            // Сохраняем стандартную рамку и кнопку ComboBox, заменяя только его содержимое.
            e.Paint(
                e.CellBounds,
                DataGridViewPaintParts.All & ~DataGridViewPaintParts.ContentForeground);
            string value = _vagonNumberTexts.TryGetValue(e.RowIndex, out string? savedValue)
                ? savedValue
                : Convert.ToString(e.Value) ?? string.Empty;
            TextRenderer.DrawText(
                e.Graphics,
                value,
                dataDynamicTable.Font,
                e.CellBounds,
                dataDynamicTable.ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            e.Handled = true;
        }

        // DataGridViewComboBoxCell считает неизвестный текст ошибкой, поэтому ошибку подавляем.
        private void dataDynamicTable_DataError(object? sender, DataGridViewDataErrorEventArgs e)
        {
            if (e.ColumnIndex >= 0
                && dataDynamicTable.Columns[e.ColumnIndex].Name == "VagonNumber")
            {
                e.ThrowException = false;
            }
        }
        //Загрузка формы
        private async void DynamicWeighing_Load(object sender, EventArgs e)
        {
            await ApplyColumnVisibilityAsync();
        }

        // Загружает настройки отображения после создания таблицы и формы.
        private async Task ApplyColumnVisibilityAsync()
        {
            var settingsResult = await _receiptPrintSettingsService.LoadAsync();

            if (!settingsResult.Success || settingsResult.Data == null)
            {
                _logger.LogWarning(
                    "Настройки отображения колонок не применены: {Message}",
                    settingsResult.Message);
                return;
            }

            // Изменяется только Visible у совпадающих колонок — новые колонки не создаются.
            foreach (var setting in typeof(ReceiptPrintSettings).GetProperties())
            {
                if (!dataDynamicTable.Columns.Contains(setting.Name))
                {
                    continue;
                }

                dataDynamicTable.Columns[setting.Name].Visible =
                    (bool)setting.GetValue(settingsResult.Data)!;
            }

            // Номер вагона нужен в таблице всегда, независимо от настройки квитанции.
            dataDynamicTable.Columns["VagonNumber"].Visible = true;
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

        // Подключает канал распознавания вагонов к порту 5007.
        // Ошибка канала распознавания не отменяет основное взвешивание.
        private async Task ConnectRecognitionChannelAsync()
        {
            if (_recognitionTcpService.ServerConnected)
            {
                return;
            }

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

        // Разбирает JSON RecognitionData, полученный от сервера распознавания.
        private void OnRecognitionMessageReceived(string message)
        {
            // Сервер использует Ping только для проверки канала распознавания.
            // Ответ на эту команду со стороны клиента не требуется.
            if (string.Equals(message.Trim(), "Ping", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            try
            {
                RecognitionData? recognitionData = JsonSerializer.Deserialize<RecognitionData>(
                    message,
                    JsonOptions);

                if (recognitionData is null)
                {
                    _logger.LogWarning("Сервер распознавания вернул пустые данные.");
                    return;
                }

                // Не добавляем повторное распознавание того же вагона.
                bool numberAlreadyReceived = _lastRecognitionData.Exists(data =>
                    string.Equals(
                        data.Number.Trim(),
                        recognitionData.Number.Trim(),
                        StringComparison.OrdinalIgnoreCase));

                if (numberAlreadyReceived)
                {
                    //_logger.LogInformation(
                    //    "Распознавание вагона {Number} уже получено, повторное сообщение пропущено.",
                    //    recognitionData.Number);
                    return;
                }

                _lastRecognitionData.Add(recognitionData);

                //MessageBox.Show(
                //    $"Получено распознавание вагона {recognitionData.Number}, фото {recognitionData.FileNamePhoto}, время {recognitionData.PhotoTime}.",
                //    "Распознавание вагона",
                //    MessageBoxButtons.OK,
                //    MessageBoxIcon.Information);

                _logger.LogInformation(
                    "Получено распознавание вагона {Number}, фото {FileNamePhoto}, время {PhotoTime}.",
                    recognitionData.Number,
                    recognitionData.FileNamePhoto,
                    recognitionData.PhotoTime);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Не удалось разобрать данные распознавания: {Message}.", message);
            }
        }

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
        // Периодическая проверка канала команд (порт 5005).
        // Данные по этому порту могут не приходить часами, поэтому судить о связи
        // по приёму сообщений нельзя (в отличие от канала веса, где есть таймаут).
        // Проверяем сам сокет: если соединение разорвано — запускаем переподключение.
        private void CommandChannelTimer_Tick(object? sender, EventArgs e)
        {
            if (_isClosing || !_isWeighingActive || !_currentUserService.UseCameraPhoto || !_currentUserService.UseCameraVideo || !_currentUserService.Recognition)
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
        // Отдельное переподключение канала команд (порт 5005), независимое от канала веса.
        // Вызывается из события ConnectionError этого канала и из таймера проверки живости.
        // Своё подключение, свой флаг и свой цикл повторов: обрыв 5005 не трогает 5002,
        // а обрыв 5002 не мешает восстановить 5005.
        private async void OnCommandConnectionError(Exception ex)
        {
            _logger.LogWarning(ex, "Потеряна связь по каналу команд (порт 5005).");

            // Канал команд нужен только при включённой камере и активном взвешивании.
            if (_isClosing
                || !_isWeighingActive
                || !_currentUserService.UseCameraPhoto
                || !_currentUserService.UseCameraVideo
                || !_currentUserService.Recognition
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
        private async void btnWeighing_Click(object sender, EventArgs e)
        {
            // Первое нажатие запускает взвешивание и подключается к порту 5004.
            if (btnWeighing.Text == "Начать взвешивание")
            {
                try
                {
                    // При новом подключении начинаем отслеживание списка заново.
                    _knownResultStartTimes.Clear();
                    _weighingResults.Clear();
                    _vagonNumberTexts.Clear();
                    dataDynamicTable.Rows.Clear();
                    _isFinishingWeighing = false;
                    fileNameVideo = null;
                    _lastRecognitionData.Clear();
                    _lastCaptureCommand = null;
                    await _tcpService.ConnectAsync(5004);
                    _isWeighingActive = true;
                    Interlocked.Exchange(ref _serverErrorShown, 0);

                    // Сразу после подключения проверяем, что сервер действительно
                    // активен и отвечает на команду Ping.
                    await CheckServerConnectionAsync();
                    _pingTimer.Start();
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
                        if (_currentUserService.Recognition)
                        {
                            await TrySendCaptureCommandAsync("StartRecognitionWagon");
                        }
                    }

                    if (_currentUserService.Recognition)
                    {
                        await ConnectRecognitionChannelAsync();
                    }
                    btnWeighing.Text = "Закончить взвешивание";
                }
                catch (Exception ex)
                {
                    _isWeighingActive = false;
                    commandChannelTimer.Stop();
                    await _tcpService.DisconnectAsync();
                    await _commandTcpService.DisconnectAsync();
                    await _recognitionTcpService.DisconnectAsync();
                    MessageBox.Show(ex.Message, "Ошибка подключения", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                // Перед закрытием соединения сообщаем серверу о завершении
                // динамического взвешивания. Сервис выполнит максимум 5 попыток.
                _isFinishingWeighing = true;
                _isWeighingActive = false;
                _pingTimer.Stop();
                commandChannelTimer.Stop();

                if (_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
                {
                    // Останавливаем видеозахват на сервере. Фотография при этом
                    // не запрашивается и не создаётся.
                    await TrySendCaptureCommandAsync("EndCapture");
                }

                await _tcpService.SendMessageAsync("EndDynamic", 5);
                await _tcpService.DisconnectAsync();
                await _commandTcpService.DisconnectAsync();
                await _recognitionTcpService.DisconnectAsync();
                btnWeighing.Text = "Начать взвешивание";
            }
        }

        // Обрабатывает сообщение сервера и добавляет результат в таблицу.
        private void OnMessageReceived(string message)
        {
            _logger.LogInformation("Получено сообщение от сервера." + message);

            // Ответ Pong подтверждает, что сервер получил Ping и продолжает работать.
            if (string.Equals(message.Trim(), "Pong", StringComparison.OrdinalIgnoreCase))
            {
                SetServerConnectionStatus(Color.Green);
                _pendingPong?.TrySetResult(true);
                return;
            }

            // TCP-сервис принимает данные в фоновом потоке, поэтому обновление
            // элементов Windows Forms необходимо выполнить в UI-потоке.
            if (InvokeRequired)
            {
                BeginInvoke(() => OnMessageReceived(message));
                return;
            }

            if (IsDisposed || !TryParseWeighing(message, out List<RailcarWeightResultDto> results))
            {
                return;
            }

            foreach (RailcarWeightResultDto result in results)
            {
                // Повторные сообщения с тем же временем начала игнорируются.   
                if (_knownResultStartTimes.Contains(result.StartTime)
                    || IsResultAlreadyAdded(result.StartTime))
                {
                    continue;
                }

                int rowIndex = dataDynamicTable.Rows.Add();
                DataGridViewRow row = dataDynamicTable.Rows[rowIndex];
                row.Tag = result;
                row.Cells["StartTimeColumn"].Value =
                    result.StartTime.ToString("dd.MM.yyyy HH:mm:ss");
                row.Cells["EndTimeColumn"].Value =
                    result.EndTime.ToString("dd.MM.yyyy HH:mm:ss");
                row.Cells["TotalWeightColumn"].Value = FormatWeight(result.TotalWeight);

                // Записываем веса датчиков в новые колонки в порядке их получения
                // от сервера. Если сервер прислал меньше значений, GetSensorWeight
                // возвращает 0 для оставшихся колонок.
                row.Cells["L1"].Value = FormatWeight(GetSensorWeight(result, 0));
                row.Cells["R1"].Value = FormatWeight(GetSensorWeight(result, 1));
                row.Cells["L2"].Value = FormatWeight(GetSensorWeight(result, 2));
                row.Cells["R2"].Value = FormatWeight(GetSensorWeight(result, 3));

                ProcessRecognitionForResult(row, result);

                // Запоминаем время сразу после добавления, чтобы повтор этого
                // результата в следующем сообщении не создал дубликат.
                _knownResultStartTimes.Add(result.StartTime);
                _weighingResults.Add(result);
            }
        }

        // Подставляет номер вагона из распознавания, если фотография была создана
        // во время прохождения вагона через весы.
        private void ProcessRecognitionForResult(
            DataGridViewRow row,
            RailcarWeightResultDto result)
        {
            List<RecognitionData> recognitionDatas = _lastRecognitionData
                .Where(data =>
                    data.PhotoTime >= result.StartTime
                    && data.PhotoTime <= result.EndTime)
                .ToList();

            List<string> numbers = recognitionDatas
                .Select(data => data.Number.Trim())
                .Where(number => !string.IsNullOrWhiteSpace(number))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (numbers.Count == 0
                || row.Cells["VagonNumber"] is not DataGridViewComboBoxCell comboCell)
            {
                return;
            }

            // Добавляем все найденные номера в выпадающий список ячейки.
            comboCell.Items.Clear();
            foreach (string number in numbers)
            {
                comboCell.Items.Add(number);
            }

            // В ячейке оставляем выбранным первый номер, остальные доступны в списке.
            string selectedNumber = numbers[0];
            _vagonNumberTexts[row.Index] = selectedNumber;
            comboCell.Value = selectedNumber;
        }

        // Каждые 5 секунд отправляет Ping и ожидает ответ Pong.
        private async void PingTimer_Tick(object? sender, EventArgs e)
        {
            await CheckServerConnectionAsync();
        }

        // Выполняет одну проверку доступности сервера.
        private async Task<bool> CheckServerConnectionAsync()
        {
            // Проверку не запускаем во время завершения или если другая проверка уже идёт.
            if (_isFinishingWeighing
                || !_tcpService.ServerConnected
                || Interlocked.Exchange(ref _pingInProgress, 1) != 0)
            {
                return false;
            }

            var pong = new TaskCompletionSource<bool>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            _pendingPong = pong;

            try
            {
                using var timeoutCts = new CancellationTokenSource(PingTimeoutMs);
                bool sent = await _tcpService.SendMessageAsync(
                    "Ping",
                    1,
                    timeoutCts.Token);

                if (!sent)
                {
                    // Команда не записалась в сокет — соединение считаем недоступным.
                    SetServerConnectionStatus(Color.Red);
                    _logger.LogWarning("Не удалось отправить Ping серверу.");
                    return false;
                }

                try
                {
                    // Отправка успешна, но сервер должен дополнительно подтвердить
                    // активность ответом Pong.
                    await pong.Task.WaitAsync(TimeSpan.FromMilliseconds(PingTimeoutMs));
                    _logger.LogDebug("Сервер подтвердил доступность соединения: Pong.");
                    return true;
                }
                catch (TimeoutException)
                {
                    SetServerConnectionStatus(Color.Red);
                    _logger.LogWarning("Сервер не ответил на Ping в течение 3 секунд.");
                    return false;
                }
            }
            catch (OperationCanceledException)
            {
                SetServerConnectionStatus(Color.Red);
                _logger.LogWarning("Истёк таймаут отправки Ping.");
                return false;
            }
            finally
            {
                if (ReferenceEquals(_pendingPong, pong))
                {
                    _pendingPong = null;
                }

                Interlocked.Exchange(ref _pingInProgress, 0);
            }
        }

        // Переподключается к серверу, пока пользователь не завершил взвешивание.
        private async Task ReconnectToServerAsync()
        {
            // Событие ошибки может прийти несколько раз от разных фоновых операций.
            // Только первый обработчик получает право выполнять переподключение.
            if (Interlocked.Exchange(ref _reconnectInProgress, 1) != 0)
            {
                return;
            }

            try
            {
                while (_isWeighingActive && !_isFinishingWeighing && !IsDisposed)
                {
                    try
                    {
                        // Сначала закрываем старый экземпляр соединения, затем
                        // создаём новое подключение к порту динамического взвешивания.
                        await _tcpService.DisconnectAsync();
                        await _tcpService.ConnectAsync(5004);

                        // Подключение считается восстановленным только после Pong.
                        if (await CheckServerConnectionAsync())
                        {
                            Interlocked.Exchange(ref _serverErrorShown, 0);
                            _pingTimer.Start();
                            return;
                        }

                        await _tcpService.DisconnectAsync();
                    }
                    catch (Exception ex)
                    {
                        // Ошибка отдельной попытки не прекращает цикл восстановления.
                        _logger.LogWarning(ex, "Не удалось переподключиться к серверу.");
                    }

                    // Пауза перед следующей попыткой, чтобы не создавать частые подключения.
                    await Task.Delay(5000);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _reconnectInProgress, 0);
            }
        }

        // Меняет цвет индикатора в UI-потоке, так как Ping обрабатывается асинхронно.
        private void SetServerConnectionStatus(Color color)
        {
            if (IsDisposed)
            {
                return;
            }

            if (InvokeRequired)
            {
                BeginInvoke(() => SetServerConnectionStatus(color));
                return;
            }

            lblConnectServer.BackColor = color;
        }

        // Проверяет, был ли результат с таким временем начала уже добавлен в таблицу.
        private bool IsResultAlreadyAdded(DateTime startTime)
        {
            foreach (DataGridViewRow row in dataDynamicTable.Rows)
            {
                if (row.IsNewRow || row.Cells[0].Value is null)
                {
                    continue;
                }

                if (DateTime.TryParseExact(
                        Convert.ToString(row.Cells[0].Value),
                        "dd.MM.yyyy HH:mm:ss",
                        CultureInfo.CurrentCulture,
                        DateTimeStyles.None,
                        out DateTime existingStartTime)
                    && existingStartTime == startTime)
                {
                    return true;
                }
            }

            return false;
        }

        // Разбирает JSON с результатом взвешивания вагона (или массивом результатов).
        private static bool TryParseWeighing(string message,
            out List<RailcarWeightResultDto> results)
        {
            results = new List<RailcarWeightResultDto>();

            try
            {
                using JsonDocument document = JsonDocument.Parse(message);
                JsonElement root = document.RootElement;

                // Сервер может прислать как один результат, так и массив результатов.
                if (root.ValueKind == JsonValueKind.Array)
                {
                    foreach (JsonElement element in root.EnumerateArray())
                    {
                        RailcarWeightResultDto? result =
                            element.Deserialize<RailcarWeightResultDto>(JsonOptions);

                        if (result is not null)
                        {
                            results.Add(result);
                        }
                    }
                }
                else
                {
                    RailcarWeightResultDto? result =
                        root.Deserialize<RailcarWeightResultDto>(JsonOptions);

                    if (result is not null)
                    {
                        results.Add(result);
                    }
                }

                return results.Count > 0;
            }
            catch (JsonException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        private static string FormatWeight(decimal weight)
        {
            return weight.ToString("0.##", CultureInfo.CurrentCulture);
        }

        private void OnConnectionError(Exception exception)
        {
            if (IsDisposed || _isFinishingWeighing || !_isWeighingActive)
            {
                return;
            }

            _pingTimer.Stop();
            SetServerConnectionStatus(Color.Red);

            // Запускаем восстановление в фоне, чтобы не блокировать поток интерфейса.
            _ = ReconnectToServerAsync();

            // Повторные события ошибки до восстановления не показывают новые MessageBox.
            if (Interlocked.Exchange(ref _serverErrorShown, 1) == 0)
            {
                BeginInvoke(() => MessageBox.Show(
                    exception.Message,
                    "Ошибка сервера",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error));
            }
        }

        private async void DynamicWeighing_FormClosing(object? sender, FormClosingEventArgs e)
        {
            // Отписываем обработчики и закрываем соединение перед закрытием формы.
            _isWeighingActive = false;
            _isFinishingWeighing = true;
            _pingTimer.Stop();
            _pingTimer.Tick -= PingTimer_Tick;
            _tcpService.MessageReceived -= OnMessageReceived;
            _tcpService.ConnectionError -= OnConnectionError;
            _commandTcpService.MessageReceived -= OnCommandMessageReceived;
            _commandTcpService.ConnectionError -= OnCommandConnectionError;
            _recognitionTcpService.MessageReceived -= OnRecognitionMessageReceived;
            _recognitionTcpService.ConnectionError -= OnRecognitionConnectionError;
            commandChannelTimer.Stop();
            await _tcpService.DisconnectAsync();
            await _commandTcpService.DisconnectAsync();
            await _recognitionTcpService.DisconnectAsync();
        }

        private async void btnSaveDynamicWeighing_Click(object sender, EventArgs e)
        {
            // Блокируем повторное нажатие, пока текущая операция сохранения не завершена.
            btnSaveDynamicWeighing.Enabled = false;

            try
            {
                // Завершаем редактирование ComboBox до чтения значений таблицы.
                dataDynamicTable.EndEdit();
                string operatorName = _currentUserService.CurrentUser?.Name ?? "Неизвестный пользователь";
                // Один идентификатор используется всеми взвешиваниями текущей таблицы.
                Guid receiptId = Guid.NewGuid();
                var weighings = new List<WeighingDto>();

                // Сначала проверяем и преобразуем все строки, не создавая частичную квитанцию.
                foreach (DataGridViewRow row in dataDynamicTable.Rows)
                {
                    if (row.IsNewRow)
                    {
                        continue;
                    }

                    string vagonNumber = GetVagonNumberText(row);
                    string typeWeighing = GetCellText(row, "TypeWeighing");
                    string totalWeightText = GetCellText(row, "TotalWeightColumn");

                    if (vagonNumber.Length != 8)
                    {
                        MessageBox.Show(
                            "Перед сохранением введите корректный номер вагона в каждой строке.",
                            "Предупреждение",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    if (typeWeighing != "Тара" && typeWeighing != "Брутто")
                    {
                        MessageBox.Show(
                            "Для каждой строки выберите тип взвешивания.",
                            "Предупреждение",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    if (!decimal.TryParse(
                            totalWeightText.Replace(',', '.'),
                            NumberStyles.Number,
                            CultureInfo.InvariantCulture,
                            out decimal totalWeight))
                    {
                        MessageBox.Show(
                            "Введите корректный общий вес в каждой строке.",
                            "Предупреждение",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }

                    decimal tareWeight = typeWeighing == "Тара" ? totalWeight : 0;
                    decimal grossWeight = typeWeighing == "Брутто" ? totalWeight : 0;
                    DateTime? invoiceDateTime = ParseNullableDateTime(row, "InvoiceDateTime");
                    decimal? invoiceWeighing = ParseNullableDecimal(row, "InvoiceWeighing");
                    RailcarWeightResultDto? weighingResult = row.Tag as RailcarWeightResultDto;

                    // Данные строки сохраняются с общим идентификатором квитанции.
                    weighings.Add(new WeighingDto
                    {
                        Platform1Left = GetSensorWeight(weighingResult, 0),
                        Platform1Right = GetSensorWeight(weighingResult, 1),
                        Platform2Left = GetSensorWeight(weighingResult, 2),
                        Platform2Right = GetSensorWeight(weighingResult, 3),
                        VagonNumber = vagonNumber,
                        TareWeight = tareWeight,
                        GrossWeight = grossWeight,
                        TypeWeighing = typeWeighing,
                        Shipper = GetCellText(row, "Shipper"),
                        Сonsignee = GetCellText(row, "Consignee"),
                        Сargo = GetCellText(row, "Cargo"),
                        InvoiceNumber = GetCellText(row, "InvoiceNumber"),
                        InvoiceDataTime = invoiceDateTime,
                        InvoiceWeighing = invoiceWeighing,
                        IdReceipt = receiptId
                    });
                }

                // Без строк нет смысла создавать пустую квитанцию.
                if (weighings.Count == 0)
                {
                    MessageBox.Show(
                        "В таблице нет данных для сохранения.",
                        "Предупреждение",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                // Одна квитанция объединяет все строки, сохранённые одним нажатием кнопки.
                var receiptResult = await _staticWeighingService.saveReceiptAsync(
                    receiptId,
                    "Динамическое взвешивание",
                    operatorName);

                if (!receiptResult.Success)
                {
                    MessageBox.Show(
                        $"Квитанция не была создана: {receiptResult.Message}",
                        "Ошибка сохранения",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    return;
                }

                // Сохраняем подготовленные строки последовательно, чтобы не использовать один DbContext параллельно.
                foreach (WeighingDto weighing in weighings)
                {
                    var weighingResult = await _staticWeighingService.saveWeighingAsync(weighing);

                    if (!weighingResult.Success)
                    {
                        MessageBox.Show(
                            $"Данные строки не сохранены: {weighingResult.Message}",
                            "Ошибка сохранения",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        return;
                    }

                    if (_currentUserService.UseCameraPhoto || _currentUserService.UseCameraVideo)
                    {
                        string? fileNamePhoto = _lastRecognitionData
                            .FirstOrDefault(data => string.Equals(
                                data.Number.Trim(),
                                weighing.VagonNumber.Trim(),
                                StringComparison.OrdinalIgnoreCase))
                            ?.FileNamePhoto;

                        // Видео одно для всего динамического взвешивания и
                        // сохраняется с каждой записью взвешивания.
                        var mediaResult = await _photofixationService.SaveAsync(
                            weighingResult.Data!,
                            fileNamePhoto,
                            fileNameVideo);

                        if (!mediaResult.Success)
                        {
                            MessageBox.Show(
                                "Данные взвешивания сохранены, но видео не было сохранено. Причина: "
                                + mediaResult.Message,
                                "Ошибка сохранения видео",
                                MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        }
                    }

                }

                MessageBox.Show(
                    $"Данные динамического взвешивания успешно сохранены в БД",
                    "Данные взвешивания сохранены",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
            finally
            {
                // Разрешаем повторное сохранение после успешного завершения или ошибки.
                btnSaveDynamicWeighing.Enabled = true;
            }
        }

        // Возвращает текст ячейки без риска получить null.
        private static string GetCellText(DataGridViewRow row, string columnName)
        {
            return Convert.ToString(row.Cells[columnName].Value)?.Trim() ?? string.Empty;
        }

        // Возвращает сохранённый текст номера вагона, не обращаясь к Items ComboBox.
        private string GetVagonNumberText(DataGridViewRow row)
        {
            return _vagonNumberTexts.TryGetValue(row.Index, out string? value)
                ? value.Trim()
                : GetCellText(row, "VagonNumber");
        }

        // Преобразует необязательное значение веса из ячейки таблицы;
        // пустое или некорректное значение возвращает как null.
        private static decimal? ParseNullableDecimal(DataGridViewRow row, string columnName)
        {
            string value = GetCellText(row, columnName);
            return decimal.TryParse(
                value.Replace(',', '.'),
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out decimal result)
                ? result
                : null;
        }

        // Преобразует необязательную дату накладной из ячейки таблицы;
        // пустое или некорректное значение возвращает как null.
        private static DateTime? ParseNullableDateTime(DataGridViewRow row, string columnName)
        {
            string value = GetCellText(row, columnName);
            return DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out DateTime result)
                ? result
                : null;
        }

        // Возвращает вес датчика по его позиции в списке SensorWeights.
        // Если датчика нет, для него используется нулевой вес.
        private static decimal GetSensorWeight(RailcarWeightResultDto? result, int sensorIndex)
        {
            if (result == null)
            {
                return 0;
            }

            int currentIndex = 0;
            foreach (decimal sensorWeight in result.SensorWeights.Values)
            {
                if (currentIndex++ == sensorIndex)
                {
                    return sensorWeight;
                }
            }

            return 0;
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
    }
}
