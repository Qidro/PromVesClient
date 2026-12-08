using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PromVesClient.DTO
{
    // Результат взвешивания вагона, который приходит от сервера.
    public class RailcarWeightResultDto
    {
        // Вес каждого датчика. Ключ — логический идентификатор датчика.
        // Dictionary сохраняет порядок добавления элементов в .NET 10.
        public IReadOnlyDictionary<int, decimal> SensorWeights { get; init; } =
            new Dictionary<int, decimal>();

        // Общий вес вагона.
        public decimal TotalWeight { get; init; }

        // Время начала и окончания прохода вагона.
        public DateTime StartTime { get; init; }
        public DateTime EndTime { get; init; }
    }

    // Принимает даты как в ISO 8601 (стандарт System.Text.Json),
    // так и в формате "dd.MM.yyyy HH:mm:ss", который использовался раньше.
    public class FlexibleDateTimeConverter : JsonConverter<DateTime>
    {
        private static readonly string[] SupportedFormats =
        {
            "dd.MM.yyyy HH:mm:ss",
            "dd.MM.yyyy HH:mm",
            "dd.MM.yyyy",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-dd HH:mm"
        };

        public override DateTime Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            string? value = reader.GetString();

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new JsonException("Пустое значение даты.");
            }

            if (DateTime.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.RoundtripKind,
                    out DateTime date))
            {
                return date;
            }

            if (DateTime.TryParseExact(
                    value,
                    SupportedFormats,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.None,
                    out date))
            {
                return date;
            }

            throw new JsonException($"Не удалось разобрать дату: {value}");
        }

        public override void Write(
            Utf8JsonWriter writer,
            DateTime value,
            JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }
}
