using System;
using System.Collections;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock", "4.0.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private Harmony harmony;
        private static EventMapUnlockPlugin Instance;
        private static readonly int[] TargetMaps = { 100, 101, 102, 103 };

        private void Start()
        {
            Instance = this;
            Log("START 4.0.0; safe direct event-slot override; no assembly scan or runtime method patching.");

            try
            {
                Type rowType = AccessTools.TypeByName("LobbyMapSelectInfoComponent");
                Type controllerType = AccessTools.TypeByName("LobbyMapSelectInfoScrollController");
                Type closureType = AccessTools.TypeByName("HS2.LobbyMapSelectUI+<>c__DisplayClass9_0");

                if (rowType == null || controllerType == null || closureType == null)
                    throw new TypeLoadException("Required HS2 lobby map UI type not found.");

                MethodInfo setData = AccessTools.Method(rowType, "SetData");
                MethodInfo snap = AccessTools.Method(controllerType, "OnSnapTargetChanged");
                MethodInfo callback = AccessTools.Method(closureType, "<Start>b__19");

                if (setData == null || snap == null || callback == null)
                    throw new MissingMethodException("Required lobby map method not found.");

                harmony = new Harmony("com.sanqiaixiayu.hs2.eventmapunlock");

                harmony.Patch(setData, prefix: new HarmonyMethod(
                    typeof(EventMapUnlockPlugin).GetMethod("SetDataPrefix", BindingFlags.Static | BindingFlags.NonPublic)));

                harmony.Patch(snap, postfix: new HarmonyMethod(
                    typeof(EventMapUnlockPlugin).GetMethod("SnapPostfix", BindingFlags.Static | BindingFlags.NonPublic)));

                harmony.Patch(callback,
                    prefix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod(
                        "StartCallbackPrefix", BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod(
                        "StartCallbackPostfix", BindingFlags.Static | BindingFlags.NonPublic)));

                Log("PATCH_OK SetData=" + setData);
                Log("PATCH_OK OnSnapTargetChanged=" + snap);
                Log("PATCH_OK StartCallback=" + callback);
                Log("SAFETY Assembly-CSharp scan disabled; no dynamic method patching; no GeneralEvent diagnostic patch.");
            }
            catch (Exception e)
            {
                Log("INIT_ERROR " + e);
            }
        }

        private void OnDestroy()
        {
            if (harmony != null)
                harmony.UnpatchSelf();

            if (Instance == this)
                Instance = null;
        }

        private static void SetDataPrefix(object __2)
        {
            try
            {
                object info = Read(__2, "info");
                int mapNo = ToInt(Read(info, "No"), -1);
                if (!IsTarget(mapNo))
                    return;

                bool enableWrite = Write(__2, "isEnable", true);
                bool lockWrite = Write(__2, "isLock", false);

                Log("SETDATA_UNLOCK mapNo=" + mapNo +
                    " isEnableWrite=" + enableWrite +
                    " isLockWrite=" + lockWrite);
            }
            catch (Exception e)
            {
                Log("SETDATA_ERROR " + e);
            }
        }

        private static void SnapPostfix(object __instance)
        {
            try
            {
                object selected = Read(__instance, "selectInfo");
                object info = Read(selected, "info");
                int mapNo = ToInt(Read(info, "No"), -1);
                if (!IsTarget(mapNo))
                    return;

                object button = Read(__instance, "btnStart");
                bool wrote = Write(button, "interactable", true);

                Log("START_BUTTON_UNLOCK mapNo=" + mapNo +
                    " buttonFound=" + (button != null) +
                    " interactableWrite=" + wrote);
            }
            catch (Exception e)
            {
                Log("SNAP_ERROR " + e);
            }
        }

        // Experimental shortcut:
        // keep the original selected heroine/room slot, but replace eventNos[0]
        // with the known event number whose goToFemaleMaps includes this map.
        // The game's original callback remains responsible for scene loading.
        private static bool StartCallbackPrefix(object __instance)
        {
            try
            {
                object ui = Read(__instance, "<>4__this");
                object scroll = Read(ui, "scrollCtrl");
                object selected = Read(scroll, "selectInfo");
                object info = Read(selected, "info");
                int mapNo = ToInt(Read(info, "No"), -1);

                if (!IsTarget(mapNo))
                    return true;

                int forcedEventNo = GetMappedEventNo(mapNo);
                object lobbyManager = Read(__instance, "lm");
                object eventNos = Read(lobbyManager, "eventNos");
                object roomIndexes = Read(lobbyManager, "heroineRommListIdx");

                Log("TARGET_START_CALLBACK mapNo=" + mapNo +
                    " mappedEventNo=" + forcedEventNo +
                    " eventNosBefore=" + DescribeValue(eventNos) +
                    " roomIndexes=" + DescribeValue(roomIndexes));

                bool changed = TrySetArrayElement(eventNos, 0, forcedEventNo);

                Log("DIRECT_EVENT_OVERRIDE mapNo=" + mapNo +
                    " eventNo=" + forcedEventNo +
                    " changed=" + changed +
                    " eventNosAfter=" + DescribeValue(eventNos) +
                    " roomIndexesAfter=" + DescribeValue(roomIndexes));

                // Do not suppress the original game callback.
                // Do not change heroineRommListIdx, game dictionaries, or save data.
            }
            catch (Exception e)
            {
                Log("CALLBACK_OVERRIDE_ERROR " + e + "; original callback will continue.");
            }

            return true;
        }

        private static void StartCallbackPostfix(object __instance)
        {
            try
            {
                object ui = Read(__instance, "<>4__this");
                object scroll = Read(ui, "scrollCtrl");
                object selected = Read(scroll, "selectInfo");
                object info = Read(selected, "info");
                int mapNo = ToInt(Read(info, "No"), -1);

                object lobbyManager = Read(__instance, "lm");
                object game = GetSingleton("Manager.Game");

                Log("POST_CALLBACK_STATE mapNo=" + mapNo +
                    " eventNos=" + DescribeValue(Read(lobbyManager, "eventNos")) +
                    " roomIndexes=" + DescribeValue(Read(lobbyManager, "heroineRommListIdx")) +
                    " gameEventNo=" + ToInt(Read(game, "eventNo"), -999) +
                    " gameMapNo=" + ToInt(Read(game, "mapNo"), -999));
            }
            catch (Exception e)
            {
                Log("POST_CALLBACK_STATE_ERROR " + e);
            }
        }

        private static int GetMappedEventNo(int mapNo)
        {
            // Confirmed from infoEventContentDic/goToFemaleMaps observations:
            // event 29 -> map 100; 28 -> 101; 31 -> 102; 30 -> 103.
            switch (mapNo)
            {
                case 100: return 29;
                case 101: return 28;
                case 102: return 31;
                case 103: return 30;
                default: return -1;
            }
        }

        private static bool TrySetArrayElement(object collection, int index, int value)
        {
            try
            {
                Array array = collection as Array;
                if (array != null && index >= 0 && index < array.Length)
                {
                    Type elementType = array.GetType().GetElementType();
                    array.SetValue(Convert.ChangeType(value, elementType), index);
                    return true;
                }

                IList list = collection as IList;
                if (list != null && index >= 0 && index < list.Count)
                {
                    list[index] = value;
                    return true;
                }
            }
            catch (Exception e)
            {
                Log("DIRECT_EVENT_OVERRIDE_WRITE_ERROR " + e);
            }

            return false;
        }

        private static bool IsTarget(int mapNo)
        {
            return Array.IndexOf(TargetMaps, mapNo) >= 0;
        }

        private static object GetSingleton(string typeName)
        {
            try
            {
                Type type = AccessTools.TypeByName(typeName);
                MethodInfo getter = type == null ? null : AccessTools.Method(type, "get_Instance");
                return getter == null ? null : getter.Invoke(null, null);
            }
            catch (Exception e)
            {
                Log("SINGLETON_READ_ERROR " + typeName + " :: " + e.Message);
                return null;
            }
        }

        private static object Read(object obj, string name)
        {
            if (obj == null)
                return null;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            for (Type type = obj.GetType(); type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(name, flags);
                if (field != null)
                {
                    try { return field.GetValue(obj); }
                    catch { }
                }

                PropertyInfo property = type.GetProperty(name, flags);
                if (property != null && property.CanRead)
                {
                    try { return property.GetValue(obj, null); }
                    catch { }
                }
            }

            return null;
        }

        private static bool Write(object obj, string name, object value)
        {
            if (obj == null || value == null)
                return false;

            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public |
                BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

            for (Type type = obj.GetType(); type != null; type = type.BaseType)
            {
                FieldInfo field = type.GetField(name, flags);
                if (field != null && field.FieldType.IsAssignableFrom(value.GetType()))
                {
                    try
                    {
                        field.SetValue(obj, value);
                        return true;
                    }
                    catch { }
                }

                PropertyInfo property = type.GetProperty(name, flags);
                if (property != null && property.CanWrite &&
                    property.PropertyType.IsAssignableFrom(value.GetType()))
                {
                    try
                    {
                        property.SetValue(obj, value, null);
                        return true;
                    }
                    catch { }
                }
            }

            return false;
        }

        private static int ToInt(object value, int fallback)
        {
            try { return Convert.ToInt32(value); }
            catch { return fallback; }
        }

        private static string DescribeValue(object value)
        {
            if (value == null)
                return "null";

            Array array = value as Array;
            if (array != null)
            {
                string[] values = new string[array.Length];
                for (int i = 0; i < array.Length; i++)
                    values[i] = Convert.ToString(array.GetValue(i));
                return value.GetType().FullName + "[" + string.Join(",", values) + "]";
            }

            IList list = value as IList;
            if (list != null)
            {
                string[] values = new string[list.Count];
                for (int i = 0; i < list.Count; i++)
                    values[i] = Convert.ToString(list[i]);
                return value.GetType().FullName + "[" + string.Join(",", values) + "]";
            }

            return value.GetType().FullName + ":" + Convert.ToString(value);
        }

        private static void Log(string message)
        {
            if (Instance != null)
                Instance.Logger.LogInfo("[HS2EMU_400] " + message);
        }
    }
}
