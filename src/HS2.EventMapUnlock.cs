
using System;
using System.Reflection;
using BepInEx;

namespace HS2EventMapUnlock
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private const string PluginGuid =
            "com.sanqiaixiayu.hs2.eventmapunlock";

        private const string PluginName =
            "HS2 Event Map Unlock";

        private const string PluginVersion = "2.3.0";

        private bool _reported;

        private void Awake()
        {
            Report("AWAKE");
        }

        private void OnEnable()
        {
            Report("ON_ENABLE");
        }

        private void Start()
        {
            Report("START");
        }

        private void Update()
        {
            if (_reported) return;

            _reported = true;
            Report("FIRST_UPDATE");
        }

        private void OnDestroy()
        {
            Report("ON_DESTROY");
        }

        private void Report(string stage)
        {
            try
            {
                Logger.LogInfo(
                    "[HS2EMU_DIAG_230] " + stage +
                    " | assembly=" +
                    Assembly.GetExecutingAssembly().FullName +
                    " | type=" + GetType().FullName +
                    " | process=" +
                    System.Diagnostics.Process
                        .GetCurrentProcess().ProcessName +
                    " | unityObject=" + (this != null)
                );
            }
            catch (Exception ex)
            {
                Logger.LogError(
                    "[HS2EMU_DIAG_230] LOG_FAILURE " + ex
                );
            }
        }
    }
}
