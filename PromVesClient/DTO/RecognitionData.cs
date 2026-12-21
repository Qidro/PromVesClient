using System;

namespace PromVesClient.DTO
{
    public class RecognitionData
    {
        // Номер вагона.
        public string Number { get; set; } = string.Empty;

        // Название фотографии.
        public string FileNamePhoto { get; set; } = string.Empty;

        // Дата и время создания фотографии.
        public DateTime PhotoTime { get; set; }
    }
}
