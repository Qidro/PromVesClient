using System.Collections.Generic;

namespace PromVesClient.Models.ConfigurationModels
{
    public class DynamicConfiguration
    {
        public List<DynamicSetting> DynamicSetting { get; set; } = new();
    }

    public class DynamicSetting
    {
        public decimal DynamicCoefficient { get; set; }
    }
}
