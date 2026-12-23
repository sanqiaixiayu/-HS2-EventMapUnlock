
using System;
using System.IO;
using System.Reflection;
using BepInEx;
using UnityEngine;

namespace HS2EventMapUnlock
{
    [BepInPlugin(
        "com.sanqiaixiayu.hs2.eventmapunlock",
        "HS2 Event Map Unlock",
        "2.4.0"
    )]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private static readonly string TracePath =
            Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "HS2EMU_DIAG_TRACE.txt"
            );

        private bool _updated;

        static EventMapUnlockPlugin()
        {
            Trace("STATIC_CTOR");
        }

        private void Awake()
        {
            Trace("AWAKE");

            try
            {
                Logger.LogInfo("[HS2EMU_DIAG_240] AWAKE");
                Debug.Log("[HS2EMU_DIAG_240] AWAKE");
            }
            catch (Exception ex)
            {
                Trace("AWAKE_LOG_EXCEPTION " + ex);
            }
        }

        private void OnEnable()
        {
            Trace("ON_ENABLE");
        }

        private void Start()
        {
            Trace("START");
        }

        private void Update()
        {
            if (_updated) return;

            _updated = true;
            Trace("FIRST_UPDATE");
        }

        private void OnDestroy()
        {
            Trace("ON_DESTROY");
        }

        private static void Trace(string message)
        {
            try
            {
                string line =
                    DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") +
                    " | " + message +
                    " | process=" +
                    System.Diagnostics.Process
                        .GetCurrentProcess().ProcessName +
                    " | assembly=" +
                    Assembly.GetExecutingAssembly().Location +
                    Environment.NewLine;

                File.AppendAllText(TracePath, line);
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
                        message + " | FILE_ERROR=" + ex +
                        Environment.NewLine
                    );
                }
                catch
                {
                }
            }
        }
    }
}
