using Microsoft.Extensions.Logging;
using PromVesClient.Service;
using PromVesClient.Service.StaticWeighingService;
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace PromVesClient.Service.TcpService
{
    public class TcpService
    {
        private TcpClient? _client;
        private NetworkStream? _stream;
        private CancellationTokenSource? _cts;
        private readonly ILogger<TcpService> _logger;
        private readonly IIPConnectConfigService _ipConnectConfigService;

        //DI
        private readonly CurrentUserService _currentUserService;
        //логи
        //поле подключения к серверу
        public bool ServerConnected { get; private set; }
        public CancellationToken Token =>
    _cts?.Token ?? CancellationToken.None;

        public TcpService(
            ILogger<TcpService> logger,
            IIPConnectConfigService ipConnectConfigService)
        {
            _logger = logger;
            _ipConnectConfigService = ipConnectConfigService;
        }

        // Устанавливает TCP-соединение, создаёт токен отмены и запускает приём сообщений.
        public async Task ConnectAsync(int port)
        {
            _client = new TcpClient();
            //получение локального IP адреса
            IPAddress ipAddress = await GetLocalIPAddressAsync();
            //подключение к серверу
            await _client.ConnectAsync(ipAddress, port)
                        .WaitAsync(TimeSpan.FromSeconds(5));

            _stream = _client.GetStream();
            _cts = new CancellationTokenSource();
            ServerConnected = true;

            // Для командного порта 5005 включаем TCP keep-alive.
            // Данные по этому порту могут не приходить часами, поэтому обычный
            // таймаут чтения здесь не используется. Без keep-alive «тихий» обрыв
            // (например, пропало питание сервера и FIN/RST не пришёл) остался бы
            // незамеченным: ReadLineAsync просто ждал бы данные бесконечно.
            // Keep-alive заставляет ОС периодически проверять соединение и
            // разрывать его, после чего чтение завершится и сработает
            // ConnectionError — форма запустит переподключение канала команд.
            if (port == 5005)
            {
                EnableKeepAlive(_client.Client);
            }

            // Для командного порта 5005 и 5004 сервер может длительное время не отвечать.
            // Поэтому на нём отключаем таймаут ожидания строки.
            _ = port == 5005 || port == 5004
                ? ReceiveMessagesWithoutTimeoutAsync(_cts.Token)
                : ReceiveMessagesAsync(_cts.Token);
        }

        // Настраивает TCP keep-alive с короткими интервалами (значения в секундах).
        // Используется только для командного канала (5005), где долгое молчание
        // сервера — норма, но обрыв связи всё равно нужно обнаруживать.
        private void EnableKeepAlive(Socket socket)
        {
            try
            {
                socket.SetSocketOption(
                    SocketOptionLevel.Socket,
                    SocketOptionName.KeepAlive,
                    true);

                // Первая проверка после 30 секунд простоя, далее каждые 10 секунд.
                socket.SetSocketOption(
                    SocketOptionLevel.Tcp,
                    SocketOptionName.TcpKeepAliveTime,
                    30);
                socket.SetSocketOption(
                    SocketOptionLevel.Tcp,
                    SocketOptionName.TcpKeepAliveInterval,
                    10);
                // После 3 неудачных проверок соединение считается разорванным.
                socket.SetSocketOption(
                    SocketOptionLevel.Tcp,
                    SocketOptionName.TcpKeepAliveRetryCount,
                    3);
            }
            catch (Exception ex)
            {
                // Тонкая настройка поддерживается не всеми системами.
                // В этом случае keep-alive остаётся включённым, но с системными
                // интервалами по умолчанию — это тоже рабочий вариант.
                _logger.LogWarning(
                    ex,
                    "Не удалось настроить параметры TCP keep-alive. Используются системные значения.");
            }
        }

        // Возвращает IP из конфигурации только при включённом UseIP,
        // иначе находит первый доступный адрес компьютера.
        public async Task<IPAddress> GetLocalIPAddressAsync()
        {
            bool useConfiguredIp = await _ipConnectConfigService.LoadUseIpAddressAsync();
            if (useConfiguredIp)
            {
                IPAddress? configuredAddress = await _ipConnectConfigService.LoadIpAddressAsync();
                if (configuredAddress is not null)
                {
                    return configuredAddress;
                }
            }

            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up)
                    continue;

                if (ni.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                    ni.NetworkInterfaceType != NetworkInterfaceType.Ethernet)
                    continue;

                var properties = ni.GetIPProperties();

                // Проверяем наличие шлюза по умолчанию
                if (!properties.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !g.Address.Equals(IPAddress.Any)))
                    continue;

                foreach (var address in properties.UnicastAddresses)
                {
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork &&
                        !IPAddress.IsLoopback(address.Address))
                    {
                        return address.Address;
                    }
                }
            }

            throw new Exception("Основной локальный IPv4 адрес не найден.");
        }
        // Отменяет чтение и освобождает ресурсы TCP-соединения.
        public async Task DisconnectAsync()
        {
            _cts?.Cancel();
            _cts?.Dispose();

            _stream?.Dispose();

            _client?.Close();
            _client?.Dispose();
            ServerConnected = false;
            _cts = null;
            _stream = null;
            _client = null;
        }

        // Проверяет живость текущего TCP-соединения без отправки данных в сеть.
        // Нужен для командного канала (5005): сервер может молчать часами, поэтому
        // отсутствие сообщений нельзя считать признаком обрыва, а таймаут чтения
        // на этом порту отключён. Poll(SelectRead) возвращает true, если в сокете
        // есть данные ИЛИ соединение закрыто удалённой стороной (тогда Available == 0).
        public bool IsConnectionAlive()
        {
            TcpClient? client = _client;

            // Соединения нет вовсе (до подключения или после DisconnectAsync).
            if (client is null || !ServerConnected)
            {
                return false;
            }

            try
            {
                Socket? socket = client.Client;

                if (socket is null)
                {
                    ServerConnected = false;
                    return false;
                }

                // Данные для чтения есть — соединение точно живо, их дочитает
                // фоновый цикл ReceiveMessagesCoreAsync. Если же сокет «читаем»,
                // но данных нет, значит пришёл FIN — соединение закрыто.
                if (socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0)
                {
                    ServerConnected = false;
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Не удалось проверить состояние TCP-соединения.");
                ServerConnected = false;
                return false;
            }
        }

        // Читает строковые сообщения сервера в фоновом режиме и передаёт их подписчикам.
        public async Task ReceiveMessagesAsync(CancellationToken token)
        {
            await ReceiveMessagesCoreAsync(token, useReadTimeout: true);
        }

        // Используется для командного порта 5005, где отсутствие сообщения
        // в течение 10 секунд не означает потерю соединения.
        private async Task ReceiveMessagesWithoutTimeoutAsync(CancellationToken token)
        {
            await ReceiveMessagesCoreAsync(token, useReadTimeout: false);
        }

        private async Task ReceiveMessagesCoreAsync(
            CancellationToken token,
            bool useReadTimeout)
        {
            try
            {
                using var reader = new StreamReader(
                    _stream,
                    Encoding.UTF8,
                    detectEncodingFromByteOrderMarks: false,
                    leaveOpen: true);

                while (!token.IsCancellationRequested)
                {
                    string? message;

                    try
                    {
                        if (useReadTimeout)
                        {
                            // Таймаут защищает обычные порты от бесконечного ожидания данных.
                            using var timeoutCts =
                                CancellationTokenSource.CreateLinkedTokenSource(token);

                            timeoutCts.CancelAfter(TimeSpan.FromSeconds(10));
                            message = await reader.ReadLineAsync(timeoutCts.Token);
                        }
                        else
                        {
                            // Для порта 5005 и 5004 ожидаем строку только до отмены соединения.
                            message = await reader.ReadLineAsync(token);
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        // Штатная отмена всего процесса чтения не является ошибкой.
                        _logger.LogInformation(
                            "Получение сообщений от сервера остановлено.");

                        ServerConnected = false;
                        return;
                    }
                    catch (OperationCanceledException) when (useReadTimeout)
                    {
                        // Истёк таймаут ожидания очередного сообщения.
                        ServerConnected = false;

                        _logger.LogWarning(
                            "Нет сообщений от сервера в течение 10 секунд.");

                        ConnectionError?.Invoke(
                            new TimeoutException(
                                "Нет сообщений от сервера в течение 10 секунд."));

                        return;
                    }

                    // null означает, что сервер закрыл соединение.
                    if (message is null)
                    {
                        ServerConnected = false;

                        _logger.LogWarning(
                            "Сервер закрыл соединение.");

                        ConnectionError?.Invoke(
                            new IOException(
                                "Сервер закрыл соединение."));

                        return;
                    }

                    // Убираем пробелы и символы перевода строки.
                    message = message.Trim();

                    // Пустые сообщения не содержат данных для обработки.
                    if (string.IsNullOrWhiteSpace(message))
                        continue;

                    _logger.LogInformation(
                        "Получено сообщение от сервера: {Message}",
                        message);

                    MessageReceived?.Invoke(message);
                }
            }
            catch (IOException ex)
            {
                ServerConnected = false;

                // При штатном отключении ошибка не передаётся в UI и не запускает переподключение.
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _logger.LogError(
                    ex,
                    "Ошибка ввода-вывода при получении данных от сервера.");

                ConnectionError?.Invoke(
                    new IOException(
                        "Ошибка ввода-вывода. Соединение с сервером потеряно.",
                        ex));
            }
            catch (ObjectDisposedException ex)
            {
                ServerConnected = false;

                // Поток мог быть закрыт штатной отменой соединения.
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _logger.LogError(
                    ex,
                    "Попытка чтения из закрытого потока.");

                ConnectionError?.Invoke(
                    new ObjectDisposedException(
                        "NetworkStream",
                        "Поток соединения с сервером был закрыт."));
            }
            catch (SocketException ex)
            {
                ServerConnected = false;

                // Не уведомляем подписчиков об ошибке, если соединение закрывается штатно.
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _logger.LogError(
                    ex,
                    "Ошибка сокета: {SocketErrorCode}",
                    ex.SocketErrorCode);

                ConnectionError?.Invoke(
                    new SocketException((int)ex.SocketErrorCode));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                ServerConnected = false;

                _logger.LogInformation(
                    "Получение сообщений от сервера остановлено.");
            }
            catch (Exception ex)
            {
                ServerConnected = false;

                // Игнорируем исключение, возникшее во время штатной остановки чтения.
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _logger.LogError(
                    ex,
                    "Необработанная ошибка при получении данных от сервера.");

                ConnectionError?.Invoke(
                    new Exception(
                        "Ошибка при получении данных от сервера.",
                        ex));
            }
        }

        // Отправляет команду серверу с исходным поведением: повторяет попытки,
        // пока соединение живо. Для ограниченного количества попыток используется
        // перегрузка SendMessageAsync(message, maxAttempts).
        public Task<bool> SendMessageAsync(string message)
        {
            return SendMessageAsync(message, int.MaxValue, CancellationToken.None);
        }

        // Отправляет команду серверу строкой "команда\n" ("\n" обязателен — разделитель для ReadLineAsync на приёме).
        // При ошибке отправки повторяет попытки каждые 500 мс, но не более maxAttempts раз.
        // Возвращает false, если соединения нет или оно закрылось до успешной отправки.
        // ВАЖНО: true означает лишь запись в сокет — подтверждений сервер не шлёт.
        public async Task<bool> SendMessageAsync(string message, int maxAttempts)
        {
            return await SendMessageAsync(message, maxAttempts, CancellationToken.None);
        }

        // Вариант отправки с внешним токеном отмены. Используется для команд,
        // которым нужен жёсткий таймаут отправки.
        public async Task<bool> SendMessageAsync(
            string message,
            int maxAttempts,
            CancellationToken cancellationToken)
        {
            if (maxAttempts < 1)
            {
                return false;
            }

            using CancellationTokenSource sendCts =
                CancellationTokenSource.CreateLinkedTokenSource(Token, cancellationToken);
            CancellationToken sendToken = sendCts.Token;

            // Нет соединения (до подключения или после DisconnectAsync).
            if (_client is null || _stream is null || !_client.Connected)
            {
                return false;
            }

            // Кодируем один раз: при повторах содержимое не меняется.
            byte[] data = Encoding.UTF8.GetBytes($"{message}\n");

            // Цикл, пока соединение живо. _client/_stream могут обнулиться в
            // DisconnectAsync параллельно с отправкой, поэтому проверяем на каждой итерации.
            int attempts = 0;

            while (attempts < maxAttempts
                && ServerConnected
                && _client is not null
                && _stream is not null
                && _client.Connected)
            {
                attempts++;

                try
                {
                    // Token прерывает запись при штатном закрытии соединения.
                    await _stream.WriteAsync(data, 0, data.Length, sendToken);
                    await _stream.FlushAsync(sendToken);

                    return true;
                }
                catch (OperationCanceledException) when (sendToken.IsCancellationRequested)
                {
                    // Соединение закрывается штатно — повторять бессмысленно.
                    break;
                }
                catch (IOException ex)
                {
                    // Временный сбой ввода-вывода: повторяем. При окончательном разрыве
                    // ServerConnected станет false в ReceiveMessagesAsync и цикл остановится.
                    _logger.LogWarning(
                        ex,
                        "Не удалось отправить команду серверу, будет повтор: {Message}",
                        message);
                }
                catch (ObjectDisposedException ex)
                {
                    // Поток уже освобождён — повторы невозможны.
                    _logger.LogWarning(
                        ex,
                        "Соединение закрыто во время отправки команды: {Message}",
                        message);

                    break;
                }
                catch (SocketException ex)
                {
                    // Ошибка сокета: повторяем, как и с IOException.
                    _logger.LogWarning(
                        ex,
                        "Ошибка сокета при отправке команды, будет повтор: {Message}",
                        message);
                }

                if (attempts >= maxAttempts)
                {
                    break;
                }

                // Пауза между попытками; при закрытии соединения во время паузы выйдет OCE.
                try
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(500), sendToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            // Соединение закрылось раньше, чем команда ушла в сеть.
            _logger.LogError(
                "Команда не доставлена: соединение с сервером закрыто. {Message}",
                message);

            return false;
        }

        // Сообщение от сервера (строка без "\n"); команды обрабатывают формы-подписчики.
        public event Action<string>? MessageReceived;

        // Потеряна связь с сервером (таймаут, обрыв, закрытие сервером); используется для переподключения.
        public event Action<Exception>? ConnectionError;
    }
}

