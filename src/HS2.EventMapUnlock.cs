using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private const string PluginGuid = "com.sanqiaixiayu.hs2.eventmapunlock";
        private const string PluginName = "HS2 Event Map Unlock";
        private const string PluginVersion = "2.2.0";

        private static ManualLogSource Log;
        private static readonly HashSet<string> LoggedStates = new HashSet<string>();
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            Logger.LogInfo("Diagnostic build 2.2.0 starting. This build DOES NOT modify map availability or button state.");

            try
            {
                Type rowType = AccessTools.TypeByName("HS2.LobbyMapSelectInfoComponent");
                Type controllerType = AccessTools.TypeByName("HS2.LobbyMapSelectInfoScrollController");
                if (rowType == null) throw new TypeLoadException("LobbyMapSelectInfoComponent not found.");
                if (controllerType == null) throw new TypeLoadException("LobbyMapSelectInfoScrollController not found.");

                MethodInfo setData = AccessTools.Method(rowType, "SetData");
                MethodInfo snapChanged = AccessTools.Method(controllerType, "OnSnapTargetChanged");
                if (setData == null) throw new MissingMethodException(rowType.FullName, "SetData");
                if (snapChanged == null) throw new MissingMethodException(controllerType.FullName, "OnSnapTargetChanged");

                _harmony = new Harmony(PluginGuid);
                Type patchType = typeof(EventMapUnlockPlugin);

                _harmony.Patch(setData,
                    prefix: new HarmonyMethod(AccessTools.Method(patchType, nameof(SetDataPrefix))),
                    postfix: new HarmonyMethod(AccessTools.Method(patchType, nameof(SetDataPostfix))));

                _harmony.Patch(snapChanged,
                    prefix: new HarmonyMethod(AccessTools.Method(patchType, nameof(SnapPrefix))),
                    postfix: new HarmonyMethod(AccessTools.Method(patchType, nameof(SnapPostfix))));

                Logger.LogInfo("PATCH_OK SetData=" + setData);
                Logger.LogInfo("PATCH_OK OnSnapTargetChanged=" + snapChanged);
                Logger.LogInfo("No candidate IDs are hard-coded. No game state is changed by this diagnostic plugin.");
            }
            catch (Exception ex)
            {
                Logger.LogError("PATCH_INSTALL_FAILED " + ex);
                if (_harmony != null) { _harmony.UnpatchSelf(); _harmony = null; }
            }
        }

        private void OnDestroy()
        {
            if (_harmony != null) { _harmony.UnpatchSelf(); _harmony = null; }
        }

        private static void SetDataPrefix(object[] __args, object __instance)
        {
            LogSetData("BEFORE", __args, __instance);
        }

        private static void SetDataPostfix(object[] __args, object __instance)
        {
            LogSetData("AFTER", __args, __instance);
        }

        private static void LogSetData(string phase, object[] args, object instance)
        {
            try
            {
                object data = FindRowData(args);
                object info = ReadMember(data, "info");
                object rawId = ReadMember(info, "No");
                object enabled = ReadMember(data, "isEnable");
                object locked = ReadMember(data, "isLock");

                string idText = rawId == null ? "<null/unreadable>" : ValueText(rawId);
                string argsText = DescribeArgs(args);
                string key = "SET|" + phase + "|" + RuntimeHelpersHash(instance) + "|" +
                    idText + "|" + ValueText(enabled) + "|" + ValueText(locked);

                if (LoggedStates.Add(key) && Log != null)
                    Log.LogInfo("SETDATA_" + phase + " id=" + idText +
                        " isEnable=" + ValueText(enabled) +
                        " isLock=" + ValueText(locked) +
                        " rowDataType=" + TypeName(data) +
                        " infoType=" + TypeName(info) +
                        " instanceType=" + TypeName(instance) +
                        " args=[" + argsText + "]");
            }
            catch (Exception ex)
            {
                if (Log != null) Log.LogError("SETDATA_LOG_EXCEPTION " + ex);
            }
        }

        private static void SnapPrefix(object __instance)
        {
            LogSnap("BEFORE", __instance);
        }

        private static void SnapPostfix(object __instance)
        {
            LogSnap("AFTER", __instance);
        }

        private static void LogSnap(string phase, object instance)
        {
            try
            {
                object selected = ReadMember(instance, "selectInfo");
                object info = ReadMember(selected, "info");
                object rawId = ReadMember(info, "No");
                object enabled = ReadMember(selected, "isEnable");
                object locked = ReadMember(selected, "isLock");
                object button = ReadMember(instance, "btnStart");
                object buttonEnabled = ReadMember(button, "interactable");

                string idText = rawId == null ? "<null/unreadable>" : ValueText(rawId);
                string key = "SNAP|" + phase + "|" + RuntimeHelpersHash(instance) + "|" +
                    idText + "|" + ValueText(enabled) + "|" + ValueText(locked) +
                    "|" + ValueText(buttonEnabled);

                if (LoggedStates.Add(key) && Log != null)
                    Log.LogInfo("SNAP_" + phase + " id=" + idText +
                        " row.isEnable=" + ValueText(enabled) +
                        " row.isLock=" + ValueText(locked) +
                        " btnStart.interactable=" + ValueText(buttonEnabled) +
                        " selectedType=" + TypeName(selected) +
                        " buttonType=" + TypeName(button) +
                        " controllerType=" + TypeName(instance));
            }
            catch (Exception ex)
            {
                if (Log != null) Log.LogError("SNAP_LOG_EXCEPTION " + ex);
            }
        }

        private static object FindRowData(object[] args)
        {
            if (args == null) return null;
            foreach (object arg in args)
            {
                if (arg == null) continue;
                if (ReadMember(arg, "info") != null &&
                    (ReadMember(arg, "isEnable") != null || ReadMember(arg, "isLock") != null))
                    return arg;
            }
            return args.Length > 2 ? args[2] : null;
        }

        private static string DescribeArgs(object[] args)
        {
            if (args == null) return "<null>";
            string result = "";
            for (int i = 0; i < args.Length; i++)
            {
                if (i > 0) result += ", ";
                object arg = args[i];
                result += i + ":" + TypeName(arg);
                if (arg != null && ReadMember(arg, "info") != null)
                {
                    object info = ReadMember(arg, "info");
                    result += "{No=" + ValueText(ReadMember(info, "No")) +
                        ",enable=" + ValueText(ReadMember(arg, "isEnable")) +
                        ",lock=" + ValueText(ReadMember(arg, "isLock")) + "}";
                }
            }
            return result;
        }

        private static object ReadMember(object instance, string name)
        {
            if (instance == null) return null;
            Type type = instance.GetType();
            FieldInfo field = AccessTools.Field(type, name);
            if (field != null) return field.GetValue(instance);
            PropertyInfo property = AccessTools.Property(type, name);
            if (property != null && property.CanRead) return property.GetValue(instance, null);
            return null;
        }

        private static string RuntimeHelpersHash(object value)
        {
            return value == null ? "null" : value.GetHashCode().ToString();
        }

        private static string TypeName(object value)
        {
            return value == null ? "<null>" : value.GetType().FullName;
        }

        private static string ValueText(object value)
        {
            return value == null ? "<null/unreadable>" : Convert.ToString(value);
        }
    }
}
