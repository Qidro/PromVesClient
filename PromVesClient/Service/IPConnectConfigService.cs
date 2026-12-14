using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace PromVesClient.Service
{
    // Предоставляет операции чтения и сохранения IP-адреса подключения.
    public interface IIPConnectConfigService
    {
        // Асинхронно загружает IPv4-адрес из файла конфигурации.
        Task<IPAddress?> LoadIpAddressAsync();
        // Асинхронно загружает признак использования IP-адреса из файла конфигурации.
        Task<bool> LoadUseIpAddressAsync();
        // Проверяет и асинхронно сохраняет IPv4-адрес в файл конфигурации.
        Task SaveIpAddressAsync(string ipText, bool useIpAddress);
    }

    // Отвечает за хранение IP-адреса подключения в IPConnectConfig.json.
    public sealed class IPConnectConfigService : IIPConnectConfigService
    {
        private readonly string _configPath = Path.Combine(
            AppContext.BaseDirectory,
            "Configuration",
            "IPConnectConfig.json");
        public async Task<IPAddress?> LoadIpAddressAsync()
        {
            try
            {
                // Асинхронное чтение не блокирует UI-поток во время обращения к диску.
                string json = await File.ReadAllTextAsync(_configPath);
                using JsonDocument config = JsonDocument.Parse(json);

                if (!config.RootElement.TryGetProperty("connection", out JsonElement connection) ||
                    !connection.TryGetProperty("ip", out JsonElement ipProperty) ||
                    ipProperty.ValueKind != JsonValueKind.String ||
                    !IPAddress.TryParse(ipProperty.GetString(), out IPAddress? ipAddress) ||
                    ipAddress.AddressFamily != AddressFamily.InterNetwork)
                {
                    return null;
                }

                return ipAddress;
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is JsonException ||
                                       ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        public async Task<bool> LoadUseIpAddressAsync()
        {
            try
            {
                // Читаем настройку UseIP из корня конфигурационного файла.
                string json = await File.ReadAllTextAsync(_configPath);
                using JsonDocument config = JsonDocument.Parse(json);

                // Если поле отсутствует или имеет другое значение, используем false.
                return config.RootElement.TryGetProperty("UseIP", out JsonElement userIpProperty) &&
                    userIpProperty.ValueKind == JsonValueKind.True;
            }
            catch (Exception ex) when (ex is IOException ||
                                       ex is JsonException ||
                                       ex is UnauthorizedAccessException)
            {
                return false;
            }
        }

        public async Task SaveIpAddressAsync(string ipText, bool useIpAddress)
        {
            // Проверяем адрес до записи файла, чтобы конфигурация не содержала некорректное значение.
            if (!IPAddress.TryParse(ipText.Trim(), out IPAddress? ipAddress) ||
                ipAddress.AddressFamily != AddressFamily.InterNetwork)
            {
                throw new FormatException("Введите корректный IPv4-адрес.");
            }

            string json = JsonSerializer.Serialize(
                new
                {
                    // Сохраняем признак использования IP-адреса из ComboBox формы.
                    connection = new
                    {
                        ip = ipAddress.ToString()
                    },
                    UseIP = useIpAddress
                },
                new JsonSerializerOptions { WriteIndented = true });

            // Каталог может отсутствовать после первой установки приложения.
            Directory.CreateDirectory(Path.GetDirectoryName(_configPath)!);

            // Асинхронная запись не блокирует UI-поток.
            await File.WriteAllTextAsync(_configPath, json);
        }
    }
}
