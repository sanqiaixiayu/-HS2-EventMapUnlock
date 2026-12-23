using System;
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
        private const string PluginVersion = "1.0.0";
        private static readonly int[] TargetMapIds = { 50, 51, 52, 53 };

        private Harmony _harmony;
        private static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            try
            {
                Type lobbyType = AccessTools.TypeByName("HS2.LobbyMapSelectUI");
                if (lobbyType == null)
                    throw new TypeLoadException("HS2.LobbyMapSelectUI was not found.");

                Type closure = lobbyType.GetNestedType("<>c", AccessTools.all);
                if (closure == null)
                    throw new TypeLoadException("LobbyMapSelectUI compiler-generated closure <>c was not found.");

                MethodInfo filter = AccessTools.Method(closure, "<InitList>b__11_1");
                if (filter == null)
                    throw new MissingMethodException(closure.FullName, "<InitList>b__11_1");

                Type controllerType = AccessTools.TypeByName("HS2.LobbyMapSelectInfoScrollController");
                if (controllerType == null)
                    throw new TypeLoadException("HS2.LobbyMapSelectInfoScrollController was not found.");

                MethodInfo init = AccessTools.Method(controllerType, "Init");
                if (init == null)
                    throw new MissingMethodException(controllerType.FullName, "Init");

                _harmony = new Harmony(PluginGuid);
                MethodInfo filterPrefix = typeof(EventMapUnlockPlugin).GetMethod(
                    "FilterPrefix", BindingFlags.Static | BindingFlags.NonPublic);
                MethodInfo initPostfix = typeof(EventMapUnlockPlugin).GetMethod(
                    "InitPostfix", BindingFlags.Static | BindingFlags.NonPublic);

                _harmony.Patch(filter, prefix: new HarmonyMethod(filterPrefix));
                _harmony.Patch(init, postfix: new HarmonyMethod(initPostfix));

                Logger.LogInfo("Installed event-map list and availability patches. IDs: 50, 51, 52, 53.");
            }
            catch (Exception ex)
            {
                Logger.LogError("Could not install event-map patches: " + ex);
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

        // Original predicate: item.Value.Draw != -1 && item.Value.Events.Contains(-1).
        // For the four event-only map records, bypass that filter; keep the
        // original game's predicate unchanged for every other map.
        private static bool FilterPrefix(object __0, ref bool __result)
        {
            try
            {
                if (__0 == null)
                    return true;

                PropertyInfo keyProperty = __0.GetType().GetProperty("Key");
                if (keyProperty == null)
                    return true;

                int mapId = Convert.ToInt32(keyProperty.GetValue(__0, null));
                if (IsTargetMap(mapId))
                {
                    __result = true;
                    return false;
                }
            }
            catch (Exception ex)
            {
                if (Log != null)
                    Log.LogWarning("Could not inspect map-list key; original filter retained. " + ex.Message);
            }

            return true;
        }

        // ScrollData carries the UI's separate availability/achievement flags.
        // Force only the four target records to be enabled and unlocked after
        // the controller has built its data array.
        private static void InitPostfix(object __instance)
        {
            try
            {
                if (__instance == null)
                    return;

                FieldInfo dataArrayField = AccessTools.Field(__instance.GetType(), "scrollerDatas");
                if (dataArrayField == null)
                {
                    if (Log != null)
                        Log.LogWarning("scrollerDatas field was not found; the list predicate patch is still active.");
                    return;
                }

                Array dataArray = dataArrayField.GetValue(__instance) as Array;
                if (dataArray == null)
                    return;

                int changed = 0;
                for (int i = 0; i < dataArray.Length; i++)
                {
                    object data = dataArray.GetValue(i);
                    if (data == null)
                        continue;

                    object info = ReadMember(data, "info");
                    if (info == null)
                        continue;

                    object rawId = ReadMember(info, "No");
                    if (rawId == null)
                        continue;

                    int mapId;
                    try { mapId = Convert.ToInt32(rawId); }
                    catch { continue; }

                    if (!IsTargetMap(mapId))
                        continue;

                    bool enableSet = SetBooleanMember(data, "isEnable", true) ||
                                     SetBooleanMember(data, "isEnabled", true);
                    bool lockSet = SetBooleanMember(data, "isLock", false);
                    dataArray.SetValue(data, i);
                    if (enableSet || lockSet)
                        changed++;
                }

                if (Log != null)
                    Log.LogInfo("Enabled and unlocked " + changed + " target event-map row(s).");
            }
            catch (Exception ex)
            {
                if (Log != null)
                    Log.LogError("Could not update event-map ScrollData flags: " + ex);
            }
        }

        private static object ReadMember(object instance, string name)
        {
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
