using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock Diagnostic", "3.1.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private static EventMapUnlockPlugin Instance;
        private Harmony harmony;
        private static readonly int[] TargetMaps = { 100, 101, 102, 103 };

        private void Start()
        {
            Instance = this;
            Log("START 3.1.0; target-map callback inspection; original start callback will be blocked for maps 100-103.");
            try
            {
                Type rowType = AccessTools.TypeByName("LobbyMapSelectInfoComponent");
                Type controllerType = AccessTools.TypeByName("LobbyMapSelectInfoScrollController");
                Type closureType = AccessTools.TypeByName("HS2.LobbyMapSelectUI+<>c__DisplayClass9_0");
                if (rowType == null || controllerType == null)
                    throw new TypeLoadException("Lobby map UI types not found.");

                harmony = new Harmony("com.sanqiaixiayu.hs2.eventmapunlock");
                MethodInfo setData = AccessTools.Method(rowType, "SetData");
                MethodInfo snap = AccessTools.Method(controllerType, "OnSnapTargetChanged");
                if (setData == null || snap == null)
                    throw new MissingMethodException("SetData or OnSnapTargetChanged not found.");

                harmony.Patch(setData, prefix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("SetDataPrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(snap, postfix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("SnapPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                Log("PATCH_OK SetData=" + setData);
                Log("PATCH_OK OnSnapTargetChanged=" + snap);

                if (closureType == null)
                {
                    Log("CALLBACK_TYPE_NOT_FOUND HS2.LobbyMapSelectUI+<>c__DisplayClass9_0");
                }
                else
                {
                    MethodInfo callback = AccessTools.Method(closureType, "<Start>b__19");
                    if (callback == null)
                        Log("CALLBACK_METHOD_NOT_FOUND <Start>b__19");
                    else
                    {
                        harmony.Patch(callback, prefix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("StartCallbackPrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                        Log("CALLBACK_PATCH_OK " + callback);
                    }
                }
            }
            catch (Exception e)
            {
                Log("INIT_ERROR " + e);
            }
        }

        private void OnDestroy()
        {
            if (harmony != null) harmony.UnpatchSelf();
            if (Instance == this) Instance = null;
        }

        private static void SetDataPrefix(object __2)
        {
            try
            {
                object info = Read(__2, "info");
                int id = ToInt(Read(info, "No"), -1);
                if (!IsTarget(id)) return;
                Write(__2, "isEnable", true);
                Write(__2, "isLock", false);
            }
            catch (Exception e) { Log("SETDATA_ERROR " + e); }
        }

        private static void SnapPostfix(object __instance)
        {
            try
            {
                object selected = Read(__instance, "selectInfo");
                object info = Read(selected, "info");
                int id = ToInt(Read(info, "No"), -1);
                if (!IsTarget(id)) return;
                object button = Read(__instance, "btnStart");
                Write(button, "interactable", true);
            }
            catch (Exception e) { Log("SNAP_ERROR " + e); }
        }

        // Diagnostic safety gate: log the original callback's inputs, then suppress its scene load
        // only when one of the four target maps is selected. Other maps behave normally.
        private static bool StartCallbackPrefix(object __instance)
        {
            int mapNo = -1;
            try
            {
                object ui = Read(__instance, "<>4__this");
                object scroll = Read(ui, "scrollCtrl");
                object selected = Read(scroll, "selectInfo");
                object info = Read(selected, "info");
                mapNo = ToInt(Read(info, "No"), -1);
                if (!IsTarget(mapNo)) return true;

                Log("TARGET_CALLBACK_BLOCKED mapNo=" + mapNo + "; original loading deliberately cancelled for diagnosis.");
                Log("SELECTED_SCROLLDATA " + DescribeFields(selected, "index", "isEnable", "isLock", "info"));
                Log("SELECTED_MAPINFO " + DescribeFields(info, "No", "AssetBundleName", "AssetName", "ThumbnailAsset"));

                object lm = Read(ui, "lm");
                object eventNos = Read(lm, "eventNos");
                object roomIndexes = Read(lm, "heroineRommListIdx");
                object heroines = Read(lm, "heroines");
                Log("LOBBY_EVENTNOS " + DescribeValue(eventNos));
                Log("LOBBY_HEROINE_ROOM_INDEXES " + DescribeValue(roomIndexes));
                Log("LOBBY_HEROINES " + DescribeHeroineList(heroines));
                Log("LOBBY_INITIAL_EVENTNO " + GetInitialEventNo(eventNos, roomIndexes));

                object game = GetSingleton("Manager.Game");
                object hscene = GetSingleton("Manager.HSceneManager");
                Log("GAME_STATE " + DescribeFields(game, "eventNo", "mapNo", "peepKind", "isConciergeAngry", "heroineList"));
                Log("HSCENE_STATE " + DescribeFields(hscene, "mapID", "females", "pngFemales", "pngMale", "pngMaleSecond"));

                object heroine0 = GetArrayItem(heroines, 0);
                object gameInfo2 = InvokeGetter(heroine0, "get_gameinfo2");
                if (gameInfo2 == null) gameInfo2 = Read(heroine0, "gameinfo2");
                Log("FIRST_HEROINE " + DescribeHeroine(heroine0));
                Log("FIRST_HEROINE_GAMEINFO2 " + DescribeFields(gameInfo2, "hCount", "escapeFlag", "nowDrawState", "isVirgin", "isAnalVirgin"));
                Log("CALLBACK_NOTE The callback obtains eventNo from LobbySceneManager first; only when it is -1 does it call GetGeneralEventNo(gameinfo2, mapNo).");
                return false;
            }
            catch (Exception e)
            {
                Log("CALLBACK_INSPECT_ERROR " + e);
                // Only suppress when the selected target map was positively identified.
                return IsTarget(mapNo) ? false : true;
            }
        }

        private static bool IsTarget(int id) { return Array.IndexOf(TargetMaps, id) >= 0; }

        private static object GetSingleton(string typeName)
        {
            try
            {
                Type t = AccessTools.TypeByName(typeName);
                MethodInfo getter = t == null ? null : AccessTools.Method(t, "get_Instance");
                return getter == null ? null : getter.Invoke(null, null);
            }
            catch (Exception e) { Log("SINGLETON_READ_ERROR " + typeName + " :: " + e.Message); return null; }
        }

        private static object InvokeGetter(object obj, string getterName)
        {
            if (obj == null) return null;
            try
            {
                MethodInfo m = AccessTools.Method(obj.GetType(), getterName);
                return m == null ? null : m.Invoke(obj, null);
            }
            catch { return null; }
        }

        private static string GetInitialEventNo(object eventNos, object roomIndexes)
        {
            try
            {
                Array eventArray = eventNos as Array;
                Array roomArray = roomIndexes as Array;
                if (eventArray == null || roomArray == null || roomArray.Length == 0) return "<unavailable>";
                Array firstRoom = roomArray.GetValue(0) as Array;
                if (firstRoom == null || firstRoom.Length == 0) return "<first room index unavailable>";
                int eventIndex = Convert.ToInt32(firstRoom.GetValue(0));
                if (eventIndex < 0 || eventIndex >= eventArray.Length) return "<event index out of range: " + eventIndex + ">";
                return Convert.ToString(eventArray.GetValue(eventIndex)) + " (eventNos[heroineRommListIdx[0][0]], index=" + eventIndex + ")";
            }
            catch (Exception e) { return "<error: " + e.Message + ">"; }
        }

        private static object GetArrayItem(object value, int index)
        {
            try { Array a = value as Array; return a != null && index >= 0 && index < a.Length ? a.GetValue(index) : null; }
            catch { return null; }
        }

        private static string DescribeHeroineList(object value)
        {
            try
            {
                Array a = value as Array;
                if (a == null) return DescribeValue(value);
                List<string> items = new List<string>();
                for (int i = 0; i < a.Length; i++) items.Add(i + ":" + DescribeHeroine(a.GetValue(i)));
                return "[" + string.Join("; ", items.ToArray()) + "]";
            }
            catch (Exception e) { return "<error: " + e.Message + ">"; }
        }

        private static string DescribeHeroine(object heroine)
        {
            if (heroine == null) return "null";
            object chaFile = Read(heroine, "chaFile");
            string fileName = Convert.ToString(Read(chaFile, "charaFileName"));
            return heroine.GetType().FullName + "{chaFileName=" + fileName + ", gameinfo2=" + (InvokeGetter(heroine, "get_gameinfo2") == null ? "null" : "present") + "}";
        }

        private static string DescribeFields(object obj, params string[] names)
        {
            if (obj == null) return "null";
            List<string> values = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                object value = Read(obj, names[i]);
                values.Add(names[i] + "=" + DescribeValue(value));
            }
            return obj.GetType().FullName + "{" + string.Join(", ", values.ToArray()) + "}";
        }

        private static string DescribeValue(object value)
        {
            if (value == null) return "null";
            if (value is string) return "\"" + value + "\"";
            if (value is Array)
            {
                Array a = (Array)value;
                List<string> values = new List<string>();
                int max = Math.Min(a.Length, 80);
                for (int i = 0; i < max; i++) values.Add(DescribeValue(a.GetValue(i)));
                if (a.Length > max) values.Add("...");
                return value.GetType().GetElementType().Name + "[" + string.Join(",", values.ToArray()) + "]";
            }
            Type t = value.GetType();
            if (t.IsPrimitive || t.IsEnum || value is decimal) return Convert.ToString(value);
            return t.FullName;
        }

        private static object Read(object obj, string name)
        {
            if (obj == null) return null;
            Type t = obj.GetType();
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fi = t.GetField(name, f);
            if (fi != null) try { return fi.GetValue(obj); } catch { }
            PropertyInfo pi = t.GetProperty(name, f);
            if (pi != null && pi.CanRead) try { return pi.GetValue(obj, null); } catch { }
            return null;
        }

        private static bool Write(object obj, string name, object value)
        {
            if (obj == null || value == null) return false;
            Type t = obj.GetType();
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fi = t.GetField(name, f);
            if (fi != null && fi.FieldType == value.GetType()) { fi.SetValue(obj, value); return true; }
            PropertyInfo pi = t.GetProperty(name, f);
            if (pi != null && pi.CanWrite && pi.PropertyType == value.GetType()) { pi.SetValue(obj, value, null); return true; }
            return false;
        }

        private static int ToInt(object value, int fallback)
        {
            try { return Convert.ToInt32(value); }
            catch { return fallback; }
        }

        private static void Log(string message)
        {
            if (Instance != null) Instance.Logger.LogInfo("[HS2EMU_310] " + message);
        }
    }
}
