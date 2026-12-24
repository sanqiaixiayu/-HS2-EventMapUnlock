using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock", "2.6.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        // Candidate IDs from the recovered 2.0.0 implementation; verify via runtime logs.
        private static readonly int[] TargetMapIds = { 50, 51, 52, 53 };
        private static readonly HashSet<int> LoggedRows = new HashSet<int>();
        private static readonly HashSet<int> LoggedSelections = new HashSet<int>();
        private static EventMapUnlockPlugin Instance;
        private Harmony _harmony;

        // DHH_AI4.dll uses Start() as its observed Unity lifecycle entry point.
        private void Start()
        {
            Instance = this;
            Logger.LogInfo("[HS2EMU_260] Start reached; installing map patches.");
            try
            {
                // Assembly-CSharp types are in the global namespace in this game build.
                Type rowType = AccessTools.TypeByName("LobbyMapSelectInfoComponent");
                Type controllerType = AccessTools.TypeByName("LobbyMapSelectInfoScrollController");
                if (rowType == null) throw new TypeLoadException("LobbyMapSelectInfoComponent was not found.");
                if (controllerType == null) throw new TypeLoadException("LobbyMapSelectInfoScrollController was not found.");

                MethodInfo setData = AccessTools.Method(rowType, "SetData");
                MethodInfo snapChanged = AccessTools.Method(controllerType, "OnSnapTargetChanged");
                if (setData == null) throw new MissingMethodException(rowType.FullName, "SetData");
                if (snapChanged == null) throw new MissingMethodException(controllerType.FullName, "OnSnapTargetChanged");

                ParameterInfo[] parameters = setData.GetParameters();
                if (parameters.Length != 4 ||
                    AccessTools.Field(parameters[2].ParameterType, "isEnable") == null ||
                    AccessTools.Field(parameters[2].ParameterType, "isLock") == null ||
                    AccessTools.Field(parameters[2].ParameterType, "info") == null)
                    throw new InvalidOperationException("SetData signature or ScrollData fields do not match; refusing to patch.");

                _harmony = new Harmony("com.sanqiaixiayu.hs2.eventmapunlock");
                MethodInfo prefix = typeof(EventMapUnlockPlugin).GetMethod("SetDataPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo postfix = typeof(EventMapUnlockPlugin).GetMethod("OnSnapTargetChangedPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                if (prefix == null || postfix == null) throw new MissingMethodException("Patch method missing.");

                _harmony.Patch(setData, prefix: new HarmonyMethod(prefix));
                _harmony.Patch(snapChanged, postfix: new HarmonyMethod(postfix));
                Logger.LogInfo("[HS2EMU_260] PATCH_OK SetData=" + setData);
                Logger.LogInfo("[HS2EMU_260] PATCH_OK OnSnapTargetChanged=" + snapChanged);
                Logger.LogInfo("[HS2EMU_260] Candidate IDs: 50, 51, 52, 53; original event-start callback untouched.");
            }
            catch (Exception ex)
            {
                Logger.LogError("[HS2EMU_260] PATCH_INSTALL_FAILED " + ex);
                if (_harmony != null) { _harmony.UnpatchSelf(); _harmony = null; }
            }
        }

        private void OnDestroy()
        {
            if (_harmony != null) { _harmony.UnpatchSelf(); _harmony = null; }
            if (Instance == this) Instance = null;
        }

        // SetData(index, isFreeH, ScrollData, onClickAction): __2 is ScrollData.
        private static void SetDataPrefix(object __2)
        {
            try
            {
                int id;
                if (!TryGetMapId(__2, out id)) return;

                if (LoggedRows.Add(id) && Instance != null)
                    Instance.Logger.LogInfo("[HS2EMU_260] MAP_ROW id=" + id +
                        " isEnable=" + ValueText(ReadMember(__2, "isEnable")) +
                        " isLock=" + ValueText(ReadMember(__2, "isLock")));

                if (!IsTargetMap(id)) return;
                bool enabled = SetBooleanMember(__2, "isEnable", true);
                bool unlocked = SetBooleanMember(__2, "isLock", false);
                if (Instance != null)
                    Instance.Logger.LogInfo("[HS2EMU_260] MAP_ROW_PATCH id=" + id +
                        " enableSet=" + enabled + " lockSet=" + unlocked);
            }
            catch (Exception ex)
            {
                if (Instance != null) Instance.Logger.LogError("[HS2EMU_260] SetData patch failed: " + ex);
            }
        }

        private static void OnSnapTargetChangedPostfix(object __instance)
        {
            try
            {
                object selected = ReadMember(__instance, "selectInfo");
                int id;
                if (!TryGetMapId(selected, out id)) return;

                if (LoggedSelections.Add(id) && Instance != null)
                    Instance.Logger.LogInfo("[HS2EMU_260] SELECTED_MAP id=" + id);
                if (!IsTargetMap(id)) return;

                object button = ReadMember(__instance, "btnStart");
                bool changed = button != null && SetBooleanMember(button, "interactable", true);
                if (Instance != null)
                    Instance.Logger.LogInfo("[HS2EMU_260] START_BUTTON id=" + id + " enabled=" + changed);
            }
            catch (Exception ex)
            {
                if (Instance != null) Instance.Logger.LogError("[HS2EMU_260] Snap patch failed: " + ex);
            }
        }

        private static bool TryGetMapId(object data, out int id)
        {
            id = -1;
            object info = ReadMember(data, "info");
            object raw = ReadMember(info, "No");
            if (raw == null) return false;
            try { id = Convert.ToInt32(raw); return true; }
            catch { return false; }
        }

        private static object ReadMember(object instance, string name)
        {
            if (instance == null) return null;
            FieldInfo field = AccessTools.Field(instance.GetType(), name);
            if (field != null) return field.GetValue(instance);
            PropertyInfo property = AccessTools.Property(instance.GetType(), name);
            if (property != null && property.CanRead) return property.GetValue(instance, null);
            return null;
        }

        private static bool SetBooleanMember(object instance, string name, bool value)
        {
            if (instance == null) return false;
            FieldInfo field = AccessTools.Field(instance.GetType(), name);
            if (field != null && field.FieldType == typeof(bool))
            {
                field.SetValue(instance, value);
                return true;
            }
            PropertyInfo property = AccessTools.Property(instance.GetType(), name);
            if (property != null && property.CanWrite && property.PropertyType == typeof(bool))
            {
                property.SetValue(instance, value, null);
                return true;
            }
            return false;
        }

        private static bool IsTargetMap(int id)
        {
            for (int i = 0; i < TargetMapIds.Length; i++)
                if (TargetMapIds[i] == id) return true;
            return false;
        }

        private static string ValueText(object value)
        {
            return value == null ? "<null>" : Convert.ToString(value);
        }
    }
}
