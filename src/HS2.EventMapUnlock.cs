
using System;
using System.IO;
using System.Runtime.CompilerServices;
using BepInEx;
using UnityEngine;

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class ModuleInitializerAttribute : Attribute
    {
    }
}

namespace HS2EventMapUnlock
{
    internal static class ModuleProbe
    {
        [ModuleInitializer]
        internal static void Initialize()
        {
            WriteTrace("MODULE_INITIALIZER");
        }

        internal static void WriteTrace(string stage)
        {
            string line =
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") +
                " | " + stage +
                " | process=" +
                System.Diagnostics.Process.GetCurrentProcess().ProcessName +
                " | assembly=" +
                typeof(ModuleProbe).Assembly.FullName +
                " | location=" +
                typeof(ModuleProbe).Assembly.Location +
                Environment.NewLine;

            try
            {
                File.AppendAllText(
                    Path.Combine(
                        AppDomain.CurrentDomain.BaseDirectory,
                        "HS2EMU_DIAG_TRACE.txt"
                    ),
                    line
                );
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(
                        Path.Combine(
                            Path.GetTempPath(),
                            "HS2EMU_DIAG_TRACE.txt"
                        ),
                        line + " | ROOT_WRITE_ERROR=" + ex +
                        Environment.NewLine
                    );
                }
                catch { }
            }
        }
    }

    [BepInPlugin(
        "com.sanqiaixiayu.hs2.eventmapunlock",
        "HS2 Event Map Unlock",
        "2.5.0"
    )]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private void Awake()
        {
            ModuleProbe.WriteTrace("AWAKE");
            Logger.LogInfo("[HS2EMU_DIAG_250] AWAKE");
            Debug.Log("[HS2EMU_DIAG_250] AWAKE");
        }

        private void OnEnable()
        {
            ModuleProbe.WriteTrace("ON_ENABLE");
        }

        private void Start()
        {
            ModuleProbe.WriteTrace("START");
        }
    }
}
