using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock Diagnostic", "3.2.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private static EventMapUnlockPlugin Instance;
        private Harmony harmony;
        private static readonly int[] TargetMaps = { 100, 101, 102, 103 };

        private void Start()
        {
            Instance = this;
            Log("START 3.2.0; corrected LobbySceneManager lookup from callback closure; target callback remains blocked for diagnosis.");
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
                    Log("CALLBACK_TYPE_NOT_FOUND HS2.LobbyMapSelectUI+<>c__DisplayClass9_0");
                else
                {
                    MethodInfo callback = AccessTools.Method(closureType, "<Start>b__19");
                    if (callback == null) Log("CALLBACK_METHOD_NOT_FOUND <Start>b__19");
                    else
                    {
                        harmony.Patch(callback, prefix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("StartCallbackPrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                        Log("CALLBACK_PATCH_OK " + callback);
                    }
                }
            }
            catch (Exception e) { Log("INIT_ERROR " + e); }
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
                Write(Read(__instance, "btnStart"), "interactable", true);
            }
            catch (Exception e) { Log("SNAP_ERROR " + e); }
        }

        // For target maps, inspect the original callback inputs but deliberately stop its scene-load path.
        // Non-target maps continue through the unmodified game callback.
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

                // IMPORTANT: lm is a field on the callback closure itself, not a field on ui.
                object lm = Read(__instance, "lm");
                Log("TARGET_CALLBACK_BLOCKED mapNo=" + mapNo + "; original loading deliberately cancelled for diagnosis.");
                Log("CALLBACK_CLOSURE_TYPE " + __instance.GetType().FullName);
                Log("CALLBACK_CLOSURE_FIELDS " + DescribeAllFields(__instance));
                Log("CALLBACK_UI " + DescribeFields(ui, "lm", "scrollCtrl"));
                Log("LOBBY_MANAGER " + DescribeObject(lm));
                Log("SELECTED_SCROLLDATA " + DescribeFields(selected, "index", "isEnable", "isLock", "info"));
                Log("SELECTED_MAPINFO " + DescribeFields(info, "No", "AssetBundleName", "AssetName", "ThumbnailAsset"));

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

                object heroine0 = GetItem(heroines, 0);
                object gameInfo2 = InvokeGetter(heroine0, "get_gameinfo2");
                if (gameInfo2 == null) gameInfo2 = Read(heroine0, "gameinfo2");
                Log("FIRST_HEROINE " + DescribeHeroine(heroine0));
                Log("FIRST_HEROINE_GAMEINFO2 " + DescribeFields(gameInfo2, "hCount", "escapeFlag", "nowDrawState", "isVirgin", "isAnalVirgin"));
                Log("CALLBACK_NOTE eventNo is read from lm.eventNos[lm.heroineRommListIdx[0][0]]; GetGeneralEventNo is only used by the original callback when that value is -1.");
                return false;
            }
            catch (Exception e)
            {
                Log("CALLBACK_INSPECT_ERROR " + e);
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

        private static object GetItem(object value, int index)
        {
            try
            {
                Array a = value as Array;
                if (a != null) return index >= 0 && index < a.Length ? a.GetValue(index) : null;
                IList list = value as IList;
                return list != null && index >= 0 && index < list.Count ? list[index] : null;
            }
            catch { return null; }
        }

        private static string GetInitialEventNo(object eventNos, object roomIndexes)
        {
            try
            {
                object firstRoom = GetItem(roomIndexes, 0);
                object firstIndex = GetItem(firstRoom, 0);
                if (firstIndex == null) return "<unavailable: first room index missing>";
                int eventIndex = Convert.ToInt32(firstIndex);
                object eventValue = GetItem(eventNos, eventIndex);
                if (eventValue == null) return "<unavailable: event index=" + eventIndex + ">";
                return Convert.ToString(eventValue) + " (eventNos[heroineRommListIdx[0][0]], index=" + eventIndex + ")";
            }
            catch (Exception e) { return "<error: " + e.Message + ">"; }
        }

        private static string DescribeHeroineList(object value)
        {
            try
            {
                IEnumerable items = value as IEnumerable;
                if (items == null || value is string) return DescribeValue(value);
                List<string> output = new List<string>();
                int i = 0;
                foreach (object item in items)
                {
                    output.Add(i + ":" + DescribeHeroine(item));
                    if (++i >= 80) { output.Add("..."); break; }
                }
                return "[" + string.Join("; ", output.ToArray()) + "]";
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

        private static string DescribeObject(object obj)
        {
            if (obj == null) return "null";
            return obj.GetType().FullName + " " + DescribeAllFields(obj);
        }

        private static string DescribeAllFields(object obj)
        {
            if (obj == null) return "null";
            List<string> values = new List<string>();
            Type t = obj.GetType();
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            while (t != null)
            {
                FieldInfo[] fields = t.GetFields(f);
                for (int i = 0; i < fields.Length; i++)
                {
                    object value = null;
                    try { value = fields[i].GetValue(obj); } catch { }
                    values.Add(fields[i].Name + "=" + DescribeValue(value));
                }
                t = t.BaseType;
            }
            return obj.GetType().FullName + "{" + string.Join(", ", values.ToArray()) + "}";
        }

        private static string DescribeFields(object obj, params string[] names)
        {
            if (obj == null) return "null";
            List<string> values = new List<string>();
            for (int i = 0; i < names.Length; i++)
                values.Add(names[i] + "=" + DescribeValue(Read(obj, names[i])));
            return obj.GetType().FullName + "{" + string.Join(", ", values.ToArray()) + "}";
        }

        private static string DescribeValue(object value)
        {
            if (value == null) return "null";
            if (value is string) return "\"" + value + "\"";
            Array array = value as Array;
            if (array != null)
            {
                List<string> values = new List<string>();
                int max = Math.Min(array.Length, 80);
                for (int i = 0; i < max; i++) values.Add(DescribeValue(array.GetValue(i)));
                if (array.Length > max) values.Add("...");
                Type element = value.GetType().GetElementType();
                return (element == null ? "Array" : element.Name) + "[" + string.Join(",", values.ToArray()) + "]";
            }
            IList list = value as IList;
            if (list != null)
            {
                List<string> values = new List<string>();
                int max = Math.Min(list.Count, 80);
                for (int i = 0; i < max; i++) values.Add(DescribeValue(list[i]));
                if (list.Count > max) values.Add("...");
                return value.GetType().FullName + "[" + string.Join(",", values.ToArray()) + "]";
            }
            Type t = value.GetType();
            if (t.IsPrimitive || t.IsEnum || value is decimal) return Convert.ToString(value);
            return t.FullName;
        }

        private static object Read(object obj, string name)
        {
            if (obj == null) return null;
            Type t = obj.GetType();
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            while (t != null)
            {
                FieldInfo fi = t.GetField(name, f);
                if (fi != null) try { return fi.GetValue(obj); } catch { }
                PropertyInfo pi = t.GetProperty(name, f);
                if (pi != null && pi.CanRead) try { return pi.GetValue(obj, null); } catch { }
                t = t.BaseType;
            }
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
            if (Instance != null) Instance.Logger.LogInfo("[HS2EMU_320] " + message);
        }
    }
}
