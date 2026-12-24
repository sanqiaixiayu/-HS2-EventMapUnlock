using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock Inspector", "3.4.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private static EventMapUnlockPlugin Instance;
        private Harmony harmony;
        private static readonly int[] TargetMaps = { 100, 101, 102, 103 };

        private void Start()
        {
            Instance = this;
            Log("START 3.4.0; reads Manager.Game event dictionary and probes GetGeneralEventNo without changing game state; target callback remains blocked.");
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
                        DumpMethodDiagnostic(callback, "START_CALLBACK_IL");
                    }
                }

                ScanEventRuleMethods();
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

                object eventContentDic = Read(game, "infoEventContentDic");
                Log("GAME_INFO_EVENT_CONTENT_DIC " + DescribeValue(eventContentDic));
                DumpTargetEventMappings(eventContentDic, 24);

                object heroine0 = GetItem(heroines, 0);
                object gameInfo2 = InvokeGetter(heroine0, "get_gameinfo2");
                if (gameInfo2 == null) gameInfo2 = Read(heroine0, "gameinfo2");
                Log("FIRST_HEROINE " + DescribeHeroine(heroine0));
                Log("FIRST_HEROINE_GAMEINFO2 " + DescribeFields(gameInfo2, "hCount", "escapeFlag", "nowDrawState", "isVirgin", "isAnalVirgin"));
                ProbeGeneralEventNumbers(gameInfo2);
                Log("CALLBACK_NOTE GetGeneralEventNo probes are read-only; the original callback remains blocked and no game state is modified.");
                return false;
            }
            catch (Exception e)
            {
                Log("CALLBACK_INSPECT_ERROR " + e);
                return IsTarget(mapNo) ? false : true;
            }
        }

        private static bool IsTarget(int id) { return Array.IndexOf(TargetMaps, id) >= 0; }

        private static bool ContainsInt(object value, int wanted)
        {
            try
            {
                Array array = value as Array;
                if (array != null)
                {
                    for (int i = 0; i < array.Length; i++)
                        if (Convert.ToInt32(array.GetValue(i)) == wanted) return true;
                    return false;
                }
                IList list = value as IList;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                        if (Convert.ToInt32(list[i]) == wanted) return true;
                }
            }
            catch { }
            return false;
        }

        // The event dictionary belongs to Manager.Game, not LobbySceneManager.
        // Print event 24 and every event whose goToFemaleMaps includes one of the four target maps.
        private static void DumpTargetEventMappings(object dictionary, int currentEventNo)
        {
            try
            {
                IDictionary map = dictionary as IDictionary;
                if (map == null)
                {
                    Log("GAME_EVENT_MAPPING_ERROR dictionary is null or does not implement IDictionary");
                    return;
                }

                Log("GAME_EVENT_MAPPING_COUNT " + map.Count);
                foreach (DictionaryEntry entry in map)
                {
                    int eventId = ToInt(entry.Key, -1);
                    object param = entry.Value;
                    object allowedMaps = Read(param, "goToFemaleMaps");
                    bool relevant = eventId == currentEventNo;
                    for (int i = 0; i < TargetMaps.Length && !relevant; i++)
                        relevant = ContainsInt(allowedMaps, TargetMaps[i]);

                    if (relevant)
                    {
                        Log("GAME_EVENT_MAPPING eventNo=" + eventId +
                            " currentEvent=" + (eventId == currentEventNo) +
                            " goToFemaleMaps=" + DescribeValue(allowedMaps) +
                            " param=" + DescribeFields(param, "No", "Name", "Title", "EventName", "goToFemaleMaps"));
                    }
                }
            }
            catch (Exception e) { Log("GAME_EVENT_MAPPING_ERROR " + e); }
        }

        // GetGeneralEventNo is called with the heroine's existing gameinfo2 and each map ID.
        // The method is inspected and invoked only for its return value; no game fields are written.
        private static void ProbeGeneralEventNumbers(object gameInfo2)
        {
            try
            {
                if (gameInfo2 == null)
                {
                    Log("GENERAL_EVENT_PROBE_SKIPPED gameinfo2 is null");
                    return;
                }

                Type calcType = AccessTools.TypeByName("HS2.GlobalHS2Calc");
                MethodInfo method = calcType == null ? null :
                    AccessTools.Method(calcType, "GetGeneralEventNo", new Type[] { gameInfo2.GetType(), typeof(int) });
                if (method == null)
                {
                    Log("GENERAL_EVENT_PROBE_METHOD_NOT_FOUND");
                    return;
                }

                int[] mapIds = { 4, 100, 101, 102, 103 };
                for (int i = 0; i < mapIds.Length; i++)
                {
                    try
                    {
                        object target = method.IsStatic ? null : GetSingleton(method.DeclaringType.FullName);
                        if (!method.IsStatic && target == null)
                        {
                            Log("GENERAL_EVENT_PROBE mapNo=" + mapIds[i] + " skipped: instance unavailable");
                            continue;
                        }
                        object result = method.Invoke(target, new object[] { gameInfo2, mapIds[i] });
                        Log("GENERAL_EVENT_PROBE mapNo=" + mapIds[i] + " result=" + DescribeValue(result));
                    }
                    catch (Exception e)
                    {
                        Exception inner = e is TargetInvocationException && e.InnerException != null ? e.InnerException : e;
                        Log("GENERAL_EVENT_PROBE mapNo=" + mapIds[i] + " ERROR " + inner.GetType().FullName + ": " + inner.Message);
                    }
                }
            }
            catch (Exception e) { Log("GENERAL_EVENT_PROBE_ERROR " + e); }
        }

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

        // In the inspected runtime, heroineRommListIdx is Int32[], not Int32[][].
        // Its first value is the index used to read eventNos.
        private static string GetInitialEventNo(object eventNos, object roomIndexes)
        {
            try
            {
                object firstIndexValue = GetItem(roomIndexes, 0);
                if (firstIndexValue == null) return "<unavailable: heroineRommListIdx[0] missing>";
                int eventIndex = Convert.ToInt32(firstIndexValue);
                if (eventIndex < 0) return "<no event slot: heroineRommListIdx[0]=" + eventIndex + ">";
                object eventValue = GetItem(eventNos, eventIndex);
                if (eventValue == null) return "<eventNos index out of range: " + eventIndex + ">";
                return Convert.ToString(eventValue) + " (eventNos[heroineRommListIdx[0]], index=" + eventIndex + ")";
            }
            catch (Exception e) { return "<error: " + e.Message + ">"; }
        }

        // Read-only inspection of the game's own event-selection implementation.
        // No LobbySceneManager fields are changed by this diagnostic pass.
        private void ScanEventRuleMethods()
        {
            try
            {
                Type gameType = AccessTools.TypeByName("Manager.Game");
                if (gameType == null) throw new TypeLoadException("Manager.Game not found; cannot inspect Assembly-CSharp.");
                Assembly asm = gameType.Assembly;
                Type[] types;
                try { types = asm.GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }

                int relevantMethods = 0;
                int generalMethods = 0;
                int mappingFields = 0;
                List<FieldInfo> trackedFields = new List<FieldInfo>();
                for (int i = 0; i < types.Length; i++)
                {
                    Type t = types[i];
                    if (t == null) continue;
                    string typeName = t.FullName ?? t.Name;
                    bool lobbyManager = typeName == "Manager.LobbySceneManager" || typeName.EndsWith("LobbySceneManager", StringComparison.Ordinal);
                    const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

                    FieldInfo[] fields;
                    bool mappingOwner = false;
                    try { fields = t.GetFields(flags); } catch { fields = new FieldInfo[0]; }
                    for (int f = 0; f < fields.Length; f++)
                    {
                        string fn = fields[f].Name;
                        if (fn.IndexOf("goToFemaleMaps", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("infoEventContentDic", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("eventNos", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            fn.IndexOf("heroineRommListIdx", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            mappingFields++;
                            if (fn.IndexOf("goToFemaleMaps", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                fn.IndexOf("infoEventContentDic", StringComparison.OrdinalIgnoreCase) >= 0) mappingOwner = true;
                            trackedFields.Add(fields[f]);
                            object staticValue = null;
                            if (fields[f].IsStatic) try { staticValue = fields[f].GetValue(null); } catch { }
                            Log("EVENT_FIELD type=" + typeName + " field=" + fn + " fieldType=" + fields[f].FieldType.FullName +
                                " token=0x" + fields[f].MetadataToken.ToString("X8") + (fields[f].IsStatic ? " staticValue=" + DescribeValue(staticValue) : ""));
                        }
                    }

                    MethodInfo[] methods;
                    try { methods = t.GetMethods(flags); } catch { continue; }
                    for (int m = 0; m < methods.Length; m++)
                    {
                        MethodInfo method = methods[m];
                        string mn = method.Name;
                        bool general = mn.IndexOf("GetGeneralEventNo", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool relevantLobby = (lobbyManager || mappingOwner) &&
                            (mn.IndexOf("Event", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             mn.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             mn.IndexOf("Room", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             mn.IndexOf("Init", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             mn.IndexOf("Set", StringComparison.OrdinalIgnoreCase) >= 0);
                        if (!general && !relevantLobby) continue;
                        if (general) generalMethods++;
                        if (relevantLobby) relevantMethods++;
                        DumpMethodDiagnostic(method, general ? "GENERAL_EVENT_METHOD" : "LOBBY_EVENT_METHOD");
                        if (general)
                        {
                            try
                            {
                                MethodInfo postfix = typeof(EventMapUnlockPlugin).GetMethod("GeneralEventPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                                harmony.Patch(method, postfix: new HarmonyMethod(postfix));
                                Log("GENERAL_EVENT_PATCH_OK " + method);
                            }
                            catch (Exception patchError) { Log("GENERAL_EVENT_PATCH_FAIL " + method + " :: " + patchError.Message); }
                        }
                    }
                }
                ScanFieldReferences(types, trackedFields);
                Log("EVENT_SCAN_SUMMARY relevantLobbyMethods=" + relevantMethods + " generalEventMethods=" + generalMethods + " matchingFields=" + mappingFields);
            }
            catch (Exception e) { Log("EVENT_SCAN_ERROR " + e); }
        }

        private static void ScanFieldReferences(Type[] types, List<FieldInfo> fields)
        {
            try
            {
                int references = 0;
                for (int i = 0; i < types.Length; i++)
                {
                    Type t = types[i];
                    if (t == null) continue;
                    MethodInfo[] methods;
                    try { methods = t.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly); }
                    catch { continue; }
                    for (int m = 0; m < methods.Length; m++)
                    {
                        MethodInfo method = methods[m];
                        MethodBody body;
                        byte[] il;
                        try { body = method.GetMethodBody(); il = body == null ? null : body.GetILAsByteArray(); }
                        catch { continue; }
                        if (il == null || il.Length < 4) continue;
                        bool methodMatched = false;
                        for (int f = 0; f < fields.Count; f++)
                        {
                            int token;
                            try { token = fields[f].MetadataToken; } catch { continue; }
                            if (!ContainsToken(il, token)) continue;
                            references++;
                            methodMatched = true;
                            Log("EVENT_FIELD_TOKEN_MATCH field=" + fields[f].DeclaringType.FullName + "." + fields[f].Name +
                                " method=" + method.DeclaringType.FullName + "." + method.Name + " signature=" + method);
                        }
                        if (methodMatched) DumpMethodDiagnostic(method, "EVENT_FIELD_ACCESS_METHOD");
                    }
                }
                Log("EVENT_FIELD_REFERENCE_SUMMARY count=" + references);
            }
            catch (Exception e) { Log("EVENT_FIELD_REFERENCE_SCAN_ERROR " + e); }
        }

        private static bool ContainsToken(byte[] il, int token)
        {
            byte b0 = (byte)(token & 0xFF);
            byte b1 = (byte)((token >> 8) & 0xFF);
            byte b2 = (byte)((token >> 16) & 0xFF);
            byte b3 = (byte)((token >> 24) & 0xFF);
            for (int i = 0; i <= il.Length - 4; i++)
                if (il[i] == b0 && il[i + 1] == b1 && il[i + 2] == b2 && il[i + 3] == b3)
                    return true;
            return false;
        }

        private static void GeneralEventPostfix(object[] __args, object __result, MethodBase __originalMethod)
        {
            try
            {
                List<string> args = new List<string>();
                if (__args != null)
                    for (int i = 0; i < __args.Length; i++)
                        args.Add(i + "=" + DescribeValue(__args[i]));
                Log("GENERAL_EVENT_CALL method=" + __originalMethod + " args=[" + string.Join(", ", args.ToArray()) + "] result=" + DescribeValue(__result));
            }
            catch (Exception e) { Log("GENERAL_EVENT_POSTFIX_ERROR " + e.Message); }
        }

        private static void DumpMethodDiagnostic(MethodInfo method, string tag)
        {
            try
            {
                MethodBody body = method.GetMethodBody();
                byte[] il = body == null ? null : body.GetILAsByteArray();
                string hex = "<no-body>";
                if (il != null)
                {
                    int count = Math.Min(il.Length, 4096);
                    StringBuilder b = new StringBuilder(count * 3);
                    for (int i = 0; i < count; i++)
                    {
                        if (i > 0) b.Append(' ');
                        b.Append(il[i].ToString("X2"));
                    }
                    if (il.Length > count) b.Append(" ... TRUNCATED totalBytes=").Append(il.Length);
                    hex = b.ToString();
                }
                string locals = "[]";
                if (body != null)
                {
                    List<string> localTypes = new List<string>();
                    foreach (LocalVariableInfo local in body.LocalVariables)
                        localTypes.Add(local.LocalIndex + ":" + local.LocalType.FullName);
                    locals = "[" + string.Join(",", localTypes.ToArray()) + "]";
                }
                Log(tag + " signature=" + method + " declaringType=" + method.DeclaringType.FullName +
                    " return=" + method.ReturnType.FullName + " locals=" + locals + " IL=" + hex);
            }
            catch (Exception e) { Log(tag + "_DUMP_ERROR method=" + method + " :: " + e.Message); }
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
            IDictionary dictionary = value as IDictionary;
            if (dictionary != null)
            {
                List<string> entries = new List<string>();
                int count = 0;
                foreach (DictionaryEntry entry in dictionary)
                {
                    entries.Add(DescribeValue(entry.Key) + "=>" + DescribeValue(entry.Value));
                    if (++count >= 40) { entries.Add("..."); break; }
                }
                return value.GetType().FullName + "{" + string.Join(",", entries.ToArray()) + "}";
            }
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
            if (Instance != null) Instance.Logger.LogInfo("[HS2EMU_340] " + message);
        }
    }
}
