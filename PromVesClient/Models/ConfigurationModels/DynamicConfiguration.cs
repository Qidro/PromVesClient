using System.Collections.Generic;

namespace PromVesClient.Models.ConfigurationModels
{
    public class DynamicConfiguration
    {
        public List<DynamicSetting> DynamicSetting { get; set; } = new();
    }

    public class DynamicSetting
    {
        public decimal DynamicCoefficient1 { get; set; }
        public decimal DynamicCoefficient2 { get; set; }

        public decimal DynamicCoefficient3 { get; set; }
        public decimal DynamicCoefficient4 { get; set; }
        public decimal DynamicCoefficient5 { get; set; }
        public decimal DynamicCoefficient6 { get; set; }
        public decimal DeviationCoefficient { get; set; }
    }
}
