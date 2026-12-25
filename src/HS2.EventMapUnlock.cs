using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock", "3.7.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private static EventMapUnlockPlugin Instance;
        private Harmony harmony;
        private static readonly int[] TargetMaps = { 100, 101, 102, 103 };

        private void Start()
        {
            Instance = this;
            Log("START 3.7.0; unlocks target map UI, observes callback state, and traces event-state field references without changing game event data.");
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
                        harmony.Patch(
                            callback,
                            prefix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("StartCallbackPrefix", BindingFlags.Static | BindingFlags.NonPublic)),
                            postfix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("StartCallbackPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                        Log("CALLBACK_PATCH_OK " + callback);
                        Log("CALLBACK_ORIGINAL_FLOW_ENABLED " + callback + " (prefix observer + postfix state capture)");
                    }
                }

                PatchEventStateWriters();
                PatchGeneralEventDiagnostic();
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
                bool enabled = Write(__2, "isEnable", true);
                bool unlocked = Write(__2, "isLock", false);
                Log("SETDATA_UNLOCK mapNo=" + id + " isEnableWrite=" + enabled + " isLockWrite=" + unlocked);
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
                bool buttonEnabled = Write(button, "interactable", true);
                Log("START_BUTTON_UNLOCK mapNo=" + id + " buttonFound=" + (button != null) + " interactableWrite=" + buttonEnabled);
            }
            catch (Exception e) { Log("SNAP_ERROR " + e); }
        }

        // Observe the original start callback without suppressing it.
        // Returning true is essential: the game's own scene-loading logic must run.
        private static bool StartCallbackPrefix(object __instance)
        {
            try
            {
                object ui = Read(__instance, "<>4__this");
                object scroll = Read(ui, "scrollCtrl");
                object selected = Read(scroll, "selectInfo");
                object info = Read(selected, "info");
                int mapNo = ToInt(Read(info, "No"), -1);
                if (!IsTarget(mapNo)) return true;

                object lm = Read(__instance, "lm");
                object eventNos = Read(lm, "eventNos");
                object roomIndexes = Read(lm, "heroineRommListIdx");
                object heroines = Read(lm, "heroines");
                string initialEvent = GetInitialEventNo(eventNos, roomIndexes);

                Log("TARGET_START_CALLBACK mapNo=" + mapNo);
                Log("CALLBACK_CLOSURE_TYPE " + __instance.GetType().FullName);
                Log("CALLBACK_UI " + DescribeFields(ui, "scrollCtrl"));
                Log("SELECTED_SCROLLDATA " + DescribeFields(selected, "index", "isEnable", "isLock", "info"));
                Log("SELECTED_MAPINFO " + DescribeFields(info, "No", "AssetBundleName", "AssetName", "ThumbnailAsset"));
                Log("LOBBY_EVENTNOS " + DescribeValue(eventNos));
                Log("LOBBY_HEROINE_ROOM_INDEXES " + DescribeValue(roomIndexes));
                Log("LOBBY_INITIAL_EVENTNO " + initialEvent);
                Log("LOBBY_HEROINES " + DescribeHeroineList(heroines));

                object game = GetSingleton("Manager.Game");
                object eventContentDic = Read(game, "infoEventContentDic");
                int currentEventNo = -1;
                try
                {
                    string digits = initialEvent.Split(' ')[0];
                    currentEventNo = Convert.ToInt32(digits);
                }
                catch { }
                Log("GAME_STATE_BEFORE_START " + DescribeFields(game, "eventNo", "mapNo", "peepKind", "isConciergeAngry", "heroineList"));
                Log("EVENT_MAPPING_FOR_TARGET currentEventNo=" + currentEventNo + " mapNo=" + mapNo);
                DumpTargetEventMappings(eventContentDic, currentEventNo);

                object heroine0 = GetItem(heroines, 0);
                object gameInfo2 = InvokeGetter(heroine0, "get_gameinfo2");
                if (gameInfo2 == null) gameInfo2 = Read(heroine0, "gameinfo2");
                Log("FIRST_HEROINE " + DescribeHeroine(heroine0));
                Log("FIRST_HEROINE_GAMEINFO2 " + DescribeFields(gameInfo2, "hCount", "escapeFlag", "nowDrawState", "isVirgin", "isAnalVirgin"));
                Log("START_CALLBACK_PASS_THROUGH mapNo=" + mapNo + "; original scene-loading callback will continue.");
            }
            catch (Exception e)
            {
                Log("CALLBACK_OBSERVER_ERROR " + e + "; original callback will continue.");
            }
            return true;
        }


        // Trace methods in Assembly-CSharp that directly reference the two event-selection
        // fields. This is deliberately narrower than the old whole-assembly semantic scan:
        // only exact metadata tokens for eventNos / heroineRommListIdx are searched.
        private void PatchEventStateWriters()
        {
            try
            {
                Type managerType = AccessTools.TypeByName("Manager.LobbySceneManager");
                if (managerType == null)
                {
                    Log("EVENT_STATE_TRACE_SKIPPED Manager.LobbySceneManager type not found");
                    return;
                }

                // The runtime fields are readable through the captured LobbySceneManager
                // instance, but they are not declared directly on the type returned by
                // TypeByName. Walk the complete inheritance chain to locate their owners.
                object managerInstance = GetSingleton("Manager.LobbySceneManager");
                Type scanType = managerInstance == null ? managerType : managerInstance.GetType();
                FieldInfo eventNosField = FindFieldInHierarchy(scanType, "eventNos");
                FieldInfo roomIndexesField = FindFieldInHierarchy(scanType, "heroineRommListIdx");
                if (eventNosField == null || roomIndexesField == null)
                {
                    Log("EVENT_STATE_TRACE_SKIPPED hierarchy fields missing eventNos=" + (eventNosField != null) +
                        " heroineRommListIdx=" + (roomIndexesField != null) +
                        " managerType=" + managerType.FullName +
                        " scanType=" + scanType.FullName +
                        " singletonAvailable=" + (managerInstance != null));
                    return;
                }

                int eventToken = eventNosField.MetadataToken;
                int roomToken = roomIndexesField.MetadataToken;
                int patched = 0;
                int scanned = 0;
                List<Type> hierarchy = new List<Type>();
                for (Type t = scanType; t != null; t = t.BaseType)
                    hierarchy.Add(t);

                // Scan declared methods on every class in the inheritance chain. This
                // catches methods implemented by a base class as well as the concrete manager.
                for (int tIndex = 0; tIndex < hierarchy.Count; tIndex++)
                {
                    Type owner = hierarchy[tIndex];
                    MethodInfo[] methods = owner.GetMethods(BindingFlags.Instance | BindingFlags.Static |
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    for (int m = 0; m < methods.Length; m++)
                    {
                        MethodInfo method = methods[m];
                        if (method == null || method.IsAbstract || method.ContainsGenericParameters) continue;
                        if (method.Name == "StartCallbackPostfix" || method.Name == "StartCallbackPrefix" ||
                            method.Name == "EventStateReferencePostfix") continue;

                        byte[] il = null;
                        try
                        {
                            MethodBody body = method.GetMethodBody();
                            if (body != null) il = body.GetILAsByteArray();
                        }
                        catch { }
                        if (il == null || il.Length < 5) continue;
                        scanned++;

                        bool referencesEventNos = ContainsMetadataToken(il, eventToken);
                        bool referencesRoomIndexes = ContainsMetadataToken(il, roomToken);
                        if (!referencesEventNos && !referencesRoomIndexes) continue;

                        try
                        {
                            harmony.Patch(method, postfix: new HarmonyMethod(
                                typeof(EventMapUnlockPlugin).GetMethod("EventStateReferencePostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                            patched++;
                            Log("EVENT_STATE_TRACE_HOOK method=" + method.DeclaringType.FullName + "." + method.Name +
                                " eventNosRef=" + referencesEventNos + " heroineRommListIdxRef=" + referencesRoomIndexes);
                        }
                        catch (Exception patchError)
                        {
                            Log("EVENT_STATE_TRACE_HOOK_FAILED method=" + method + " error=" + patchError.Message);
                        }
                    }
                }

                Log("EVENT_STATE_TRACE_READY hierarchyTypes=" + hierarchy.Count +
                    " scannedMethods=" + scanned + " patchedMethods=" + patched +
                    " scanType=" + scanType.FullName +
                    " singletonAvailable=" + (managerInstance != null) +
                    " eventNosOwner=" + eventNosField.DeclaringType.FullName +
                    " roomIndexesOwner=" + roomIndexesField.DeclaringType.FullName +
                    " eventNosToken=0x" + eventToken.ToString("X8") +
                    " heroineRommListIdxToken=0x" + roomToken.ToString("X8"));
            }
            catch (Exception e)
            {
                Log("EVENT_STATE_TRACE_ERROR " + e);
            }
        }

        private static FieldInfo FindFieldInHierarchy(Type type, string fieldName)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            for (Type t = type; t != null; t = t.BaseType)
            {
                FieldInfo field = t.GetField(fieldName, flags);
                if (field != null) return field;
            }
            return null;
        }

        private static bool ContainsMetadataToken(byte[] il, int token)
        {
            if (il == null || il.Length < 4) return false;
            byte[] bytes = BitConverter.GetBytes(token);
            for (int i = 0; i <= il.Length - bytes.Length; i++)
            {
                if (il[i] == bytes[0] && il[i + 1] == bytes[1] &&
                    il[i + 2] == bytes[2] && il[i + 3] == bytes[3])
                    return true;
            }
            return false;
        }

        private static void EventStateReferencePostfix(object __instance, MethodBase __originalMethod, object[] __args)
        {
            try
            {
                object manager = __instance != null &&
                    __instance.GetType().FullName == "Manager.LobbySceneManager"
                    ? __instance : GetSingleton("Manager.LobbySceneManager");
                if (manager == null)
                {
                    Log("EVENT_STATE_AFTER method=" + __originalMethod + " manager=null");
                    return;
                }

                List<string> args = new List<string>();
                if (__args != null)
                    for (int i = 0; i < __args.Length && i < 8; i++)
                        args.Add(i + "=" + DescribeValue(__args[i]));

                Log("EVENT_STATE_AFTER method=" + __originalMethod.DeclaringType.FullName + "." +
                    __originalMethod.Name + " args=[" + string.Join(", ", args.ToArray()) + "]" +
                    " eventNos=" + DescribeValue(Read(manager, "eventNos")) +
                    " heroineRommListIdx=" + DescribeValue(Read(manager, "heroineRommListIdx")));
            }
            catch (Exception e) { Log("EVENT_STATE_AFTER_ERROR " + e.Message); }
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
                object lm = Read(__instance, "lm");
                object game = GetSingleton("Manager.Game");
                Log("POST_CALLBACK_STATE mapNo=" + mapNo +
                    " eventNos=" + DescribeValue(Read(lm, "eventNos")) +
                    " heroineRommListIdx=" + DescribeValue(Read(lm, "heroineRommListIdx")) +
                    " game=" + DescribeFields(game, "eventNo", "mapNo", "peepKind", "isConciergeAngry", "heroineList"));
            }
            catch (Exception e) { Log("POST_CALLBACK_STATE_ERROR " + e); }
        }

        private void PatchGeneralEventDiagnostic()
        {
            try
            {
                Type calcType = AccessTools.TypeByName("HS2.GlobalHS2Calc");
                Type gameInfoType = AccessTools.TypeByName("AIChara.ChaFileGameInfo2");
                if (calcType == null || gameInfoType == null)
                {
                    Log("GENERAL_EVENT_DIAGNOSTIC_SKIPPED type not found; start flow is unaffected.");
                    return;
                }

                MethodInfo method = AccessTools.Method(calcType, "GetGeneralEventNo", new Type[] { gameInfoType, typeof(int) });
                if (method == null)
                {
                    Log("GENERAL_EVENT_DIAGNOSTIC_SKIPPED exact method signature not found; start flow is unaffected.");
                    return;
                }

                MethodInfo postfix = typeof(EventMapUnlockPlugin).GetMethod("GeneralEventPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                harmony.Patch(method, postfix: new HarmonyMethod(postfix));
                Log("GENERAL_EVENT_DIAGNOSTIC_PATCH_OK " + method);
            }
            catch (Exception e)
            {
                Log("GENERAL_EVENT_DIAGNOSTIC_PATCH_ERROR " + e + "; start flow is unaffected.");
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
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            while (t != null)
            {
                FieldInfo fi = t.GetField(name, f);
                if (fi != null && fi.FieldType.IsAssignableFrom(value.GetType()))
                {
                    try { fi.SetValue(obj, value); return true; } catch { }
                }
                PropertyInfo pi = t.GetProperty(name, f);
                if (pi != null && pi.CanWrite && pi.PropertyType.IsAssignableFrom(value.GetType()))
                {
                    try { pi.SetValue(obj, value, null); return true; } catch { }
                }
                t = t.BaseType;
            }
            return false;
        }

        private static int ToInt(object value, int fallback)
        {
            try { return Convert.ToInt32(value); }
            catch { return fallback; }
        }

        private static void Log(string message)
        {
            if (Instance != null) Instance.Logger.LogInfo("[HS2EMU_370] " + message);
        }
    }
}
