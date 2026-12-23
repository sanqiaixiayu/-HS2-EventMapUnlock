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
        private const string PluginVersion = "2.0.0";

        // IDs confirmed in the game's map data for the four event-only locations.
        private static readonly int[] TargetMapIds = { 50, 51, 52, 53 };
        private static readonly HashSet<int> LoggedMapIds = new HashSet<int>();

        private Harmony _harmony;
        private static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            try
            {
                Type rowComponentType = AccessTools.TypeByName("HS2.LobbyMapSelectInfoComponent");
                Type controllerType = AccessTools.TypeByName("HS2.LobbyMapSelectInfoScrollController");

                if (rowComponentType == null)
                    throw new TypeLoadException("HS2.LobbyMapSelectInfoComponent was not found.");
                if (controllerType == null)
                    throw new TypeLoadException("HS2.LobbyMapSelectInfoScrollController was not found.");

                MethodInfo setData = AccessTools.Method(rowComponentType, "SetData");
                MethodInfo snapChanged = AccessTools.Method(controllerType, "OnSnapTargetChanged");

                if (setData == null)
                    throw new MissingMethodException(rowComponentType.FullName, "SetData");
                if (snapChanged == null)
                    throw new MissingMethodException(controllerType.FullName, "OnSnapTargetChanged");

                ParameterInfo[] parameters = setData.GetParameters();
                if (parameters.Length != 4 ||
                    AccessTools.Field(parameters[2].ParameterType, "isEnable") == null ||
                    AccessTools.Field(parameters[2].ParameterType, "isLock") == null ||
                    AccessTools.Field(parameters[2].ParameterType, "info") == null)
                {
                    throw new InvalidOperationException(
                        "SetData signature or ScrollData fields do not match the inspected game assembly; refusing to patch.");
                }

                _harmony = new Harmony(PluginGuid);

                MethodInfo setDataPrefix = typeof(EventMapUnlockPlugin).GetMethod(
                    "SetDataPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo snapPostfix = typeof(EventMapUnlockPlugin).GetMethod(
                    "OnSnapTargetChangedPostfix", BindingFlags.Static | BindingFlags.NonPublic);

                if (setDataPrefix == null || snapPostfix == null)
                    throw new MissingMethodException("One or more plugin patch methods were not found.");

                _harmony.Patch(setData, prefix: new HarmonyMethod(setDataPrefix));
                _harmony.Patch(snapChanged, postfix: new HarmonyMethod(snapPostfix));

                Logger.LogInfo("Installed focused event-map availability patches for map IDs 50, 51, 52, 53.");
                Logger.LogInfo("The original map-list filter and the game's original start-event callback are left unchanged.");
            }
            catch (Exception ex)
            {
                Logger.LogError("Initialization failed; rolling back all patches. " + ex);
                if (_harmony != null)
                {
                    _harmony.UnpatchSelf();
                    _harmony = null;
                }
            }
        }

        private void OnDestroy()
        {
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
                _harmony = null;
            }
        }

        // SetData receives (index, isFreeH, ScrollData, onClickAction).
        // Change only the four event-only records before the original method
        // copies their availability and lock state into the row UI.
        private static void SetDataPrefix(object __2)
        {
            try
            {
                int mapId;
                if (!TryGetMapId(__2, out mapId) || !IsTargetMap(mapId))
                    return;

                bool enableSet = SetBooleanMember(__2, "isEnable", true);
                bool lockSet = SetBooleanMember(__2, "isLock", false);

                if ((!enableSet || !lockSet) && Log != null)
                    Log.LogWarning("Could not update both availability flags for event map " + mapId + ".");

                if (Log != null && LoggedMapIds.Add(mapId))
                    Log.LogInfo("Enabled event-map row " + mapId + " before its UI was populated.");
            }
            catch (Exception ex)
            {
                if (Log != null)
                    Log.LogError("SetData patch failed safely: " + ex);
            }
        }

        // The game's snap handler derives the bottom Start button's state
        // from the selected row. Ensure that same button is enabled for the
        // four target maps, without changing any other map's behavior.
        private static void OnSnapTargetChangedPostfix(object __instance)
        {
            try
            {
                object selected = ReadMember(__instance, "selectInfo");
                int mapId;
                if (!TryGetMapId(selected, out mapId) || !IsTargetMap(mapId))
                    return;

                object startButton = ReadMember(__instance, "btnStart");
                if (startButton == null || !SetBooleanMember(startButton, "interactable", true))
                {
                    if (Log != null)
                        Log.LogWarning("Could not enable the Start button for event map " + mapId + ".");
                }
            }
            catch (Exception ex)
            {
                if (Log != null)
                    Log.LogError("Start-button availability patch failed safely: " + ex);
            }
        }

        private static bool TryGetMapId(object scrollData, out int mapId)
        {
            mapId = -1;
            if (scrollData == null)
                return false;

            object info = ReadMember(scrollData, "info");
            if (info == null)
                return false;

            object rawId = ReadMember(info, "No");
            if (rawId == null)
                return false;

            try
            {
                mapId = Convert.ToInt32(rawId);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static object ReadMember(object instance, string name)
        {
            if (instance == null)
                return null;

            Type type = instance.GetType();
            FieldInfo field = AccessTools.Field(type, name);
            if (field != null)
                return field.GetValue(instance);

            PropertyInfo property = AccessTools.Property(type, name);
            if (property != null && property.CanRead)
                return property.GetValue(instance, null);

            return null;
        }

        private static bool SetBooleanMember(object instance, string name, bool value)
        {
            if (instance == null)
                return false;

            Type type = instance.GetType();
            FieldInfo field = AccessTools.Field(type, name);
            if (field != null && field.FieldType == typeof(bool))
            {
                field.SetValue(instance, value);
                return true;
            }

            PropertyInfo property = AccessTools.Property(type, name);
            if (property != null && property.CanWrite && property.PropertyType == typeof(bool))
            {
                property.SetValue(instance, value, null);
                return true;
            }

            return false;
        }

        private static bool IsTargetMap(int mapId)
        {
            for (int i = 0; i < TargetMapIds.Length; i++)
                if (TargetMapIds[i] == mapId)
                    return true;
            return false;
        }
    }
}
