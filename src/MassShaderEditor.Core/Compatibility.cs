using BepInEx;
using BepInEx.Bootstrap;
using ChaCustom;
using System.Collections.Generic;

namespace MassShaderEditor.Koikatu {
    internal static class Compatibility {
        internal static int accMoverPresence = 0;

        static Compatibility() {
            if (Chainloader.PluginInfos.TryGetValue("starstorm.accmover", out PluginInfo accMoverInfo)) {
                var v = accMoverInfo.Metadata.Version;
                if (v.Major > 1 || (v.Minor >= 3)) {
                    accMoverPresence = 2;
                } else {
                    accMoverPresence = 1;
                    MassShaderEditor.Instance.Log("Outdated AccMover plugin detected! Update AccMover to 1.3 or later to enable editing all selected accessories!", 5);
                }
            }
        }

        internal static IEnumerable<KeyValuePair<int, CvsAccessory>> AccMoverSelects() {
            if (accMoverPresence < 2) return null;
            return DoAccMoverSelects();

            IEnumerable<KeyValuePair<int, CvsAccessory>> DoAccMoverSelects() {
                return AccMover.AccMover.SelectedAccs();
            }
        }
    }
}
