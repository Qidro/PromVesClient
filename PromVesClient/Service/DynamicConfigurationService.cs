using Microsoft.Extensions.Logging;
using PromVesClient.Models.ConfigurationModels;
using System.Text.Json;

namespace PromVesClient.Service
{

    // Отвечает за чтение и запись коэффициентов динамического взвешивания.
    public class DynamicConfigurationService
    {
        private const string ConfigurationPath =
            @"C:\PromVesNew\PromVesServer\Configuration\ConfigDynamic.json";

        private readonly ILogger<DynamicConfigurationService> _logger;

        // Форматирование делает файл удобным для просмотра и ручного редактирования
        private readonly JsonSerializerOptions _jsonOptions = new()
        {
            WriteIndented = true
        };

        public DynamicConfigurationService(
            ILogger<DynamicConfigurationService> logger)
        {
            _logger = logger;
        }

        // Загружает коэффициенты из первого элемента массива DynamicSetting.
        public async Task<ServiceResult<DynamicSetting>> LoadCoefficientAsync()
        {
            try
            {
                if (!File.Exists(ConfigurationPath))
                {
                    return ServiceResult<DynamicSetting>.Fail(
                        $"Файл настроек не найден: {ConfigurationPath}");
                }

                // Читаем файл асинхронно, чтобы не блокировать UI-поток формы
                string json = await File.ReadAllTextAsync(ConfigurationPath);
                DynamicConfiguration? configuration =
                    JsonSerializer.Deserialize<DynamicConfiguration>(
                        json,
                        _jsonOptions);

                if (configuration?.DynamicSetting is not { Count: > 0 })
                {
                    return ServiceResult<DynamicSetting>.Fail(
                        "В файле отсутствует настройка DynamicSetting.");
                }

                return ServiceResult<DynamicSetting>.Ok(
                    configuration.DynamicSetting[0]);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Некорректный формат ConfigDynamic.json.");
                return ServiceResult<DynamicSetting>.Fail(
                    "Файл ConfigDynamic.json имеет некорректный формат.");
            }
            catch (IOException ex)
            {
                _logger.LogError(ex, "Ошибка чтения ConfigDynamic.json.");
                return ServiceResult<DynamicSetting>.Fail(
                    "Не удалось прочитать ConfigDynamic.json.");
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError(ex, "Нет доступа к ConfigDynamic.json.");
                return ServiceResult<DynamicSetting>.Fail(
                    "Нет доступа к ConfigDynamic.json.");
            }
        }

        // Сохраняет все коэффициенты в структуру JSON, ожидаемую сервером.
        public async Task<ServiceResult> SaveCoefficientAsync(DynamicSetting setting)
        {
            try
            {
                var configuration = new DynamicConfiguration
                {
                    DynamicSetting = new List<DynamicSetting>
                    {
                        new()
                        {
                            DynamicCoefficient1 = setting.DynamicCoefficient1,
                            DynamicCoefficient2 = setting.DynamicCoefficient2,
                            DynamicCoefficient3 = setting.DynamicCoefficient3,
                            DynamicCoefficient4 = setting.DynamicCoefficient4,
                            DynamicCoefficient5 = setting.DynamicCoefficient5,
                            DynamicCoefficient6 = setting.DynamicCoefficient6,
                            DeviationCoefficient = setting.DeviationCoefficient
                        }
                    }
                };

                // Перезаписываем только нужную конфигурацию, сохраняя структуру файла.
                string json = JsonSerializer.Serialize(
                    configuration,
                    _jsonOptions);
                await File.WriteAllTextAsync(ConfigurationPath, json);

                _logger.LogInformation(
                    "Динамический коэффициент сохранен в {Path}.",
                    ConfigurationPath);

                return ServiceResult.Ok();
            }
            catch (UnauthorizedAccessException ex)
            {
                _logger.LogError(ex, "Нет доступа для записи ConfigDynamic.json.");
                return ServiceResult.Fail("Нет доступа к ConfigDynamic.json.");
            }
            catch (IOException ex)
            {
                _logger.LogError(ex, "Ошибка записи ConfigDynamic.json.");
                return ServiceResult.Fail("Не удалось сохранить ConfigDynamic.json.");
            }
        }
    }
}
