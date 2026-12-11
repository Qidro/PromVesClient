using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Text.Json;
using System.Windows.Forms;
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

        private readonly ILogger<DynamicWeighing> _logger;
        private readonly ReceiptPrintSettingsService _receiptPrintSettingsService;
        private readonly StaticWeighingService _staticWeighingService;
        private readonly CurrentUserService _currentUserService;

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
        // Гарантирует одно уведомление за один случай потери связи.
        private int _serverErrorShown;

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

        // Инициализирует форму и подписывает её на события TCP-сервиса.
        public DynamicWeighing(
            TcpService tcpService,
            ILogger<DynamicWeighing> logger,
            ReceiptPrintSettingsService receiptPrintSettingsService,
            StaticWeighingService staticWeighingService,
            CurrentUserService currentUserService)
        {
            _tcpService = tcpService;
            _logger = logger;
            _receiptPrintSettingsService = receiptPrintSettingsService;
            _staticWeighingService = staticWeighingService;
            _currentUserService = currentUserService;
            InitializeComponent();
            dataDynamicTable.EditingControlShowing += dataGridViewReceipts_EditingControlShowing;
            dataDynamicTable.CellValidating += dataGridViewReceipts_CellValidating;
            dataDynamicTable.CellPainting += dataDynamicTable_CellPainting;
            dataDynamicTable.DataError += dataDynamicTable_DataError;

            _tcpService.MessageReceived += OnMessageReceived;
            _tcpService.ConnectionError += OnConnectionError;
            FormClosing += DynamicWeighing_FormClosing;

            _pingTimer.Interval = PingIntervalMs;
            _pingTimer.Tick += PingTimer_Tick;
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
                    await _tcpService.ConnectAsync(5004);
                    _isWeighingActive = true;
                    Interlocked.Exchange(ref _serverErrorShown, 0);

                    // Сразу после подключения проверяем, что сервер действительно
                    // активен и отвечает на команду Ping.
                    await CheckServerConnectionAsync();
                    _pingTimer.Start();
                    btnWeighing.Text = "Закончить взвешивание";
                }
                catch (Exception ex)
                {
                    await _tcpService.DisconnectAsync();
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
                await _tcpService.SendMessageAsync("EndDynamic", 5);
                await _tcpService.DisconnectAsync();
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

                // Запоминаем время сразу после добавления, чтобы повтор этого
                // результата в следующем сообщении не создал дубликат.
                _knownResultStartTimes.Add(result.StartTime);
                _weighingResults.Add(result);
            }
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
            await _tcpService.DisconnectAsync();
        }

        private async void btnSaveDynamicWeighing_Click(object sender, EventArgs e)
        {
            // Блокируем повторное нажатие, пока текущая операция сохранения не завершена.
            btnSaveDynamicWeighing.Enabled = false;

            try
            {
                // Завершаем редактирование ComboBox до чтения значений таблицы.
                dataDynamicTable.EndEdit();
                int savedRows = 0;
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

                    savedRows++;
                }

                MessageBox.Show(
                    $"Сохранено строк: {savedRows}.",
                    "Данные сохранены",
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
    }
}
