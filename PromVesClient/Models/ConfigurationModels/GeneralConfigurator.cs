using System;
using System.Collections.Generic;
using System.Text;

namespace PromVesClient.Models.ConfigurationModels
{
    public class GeneralConfigurator
    {
        public string Protocol { get; set; } = string.Empty;

        public string Board { get; set; } = string.Empty;

        public bool UseCameraPhoto { get; set; }

        public bool UseCameraVideo { get; set; }

        //режим динамического отображения состояния
        public bool StateDynamic { get; set; }

        //распознавание состояния
        public bool Recognition { get; set; }
    }
}
