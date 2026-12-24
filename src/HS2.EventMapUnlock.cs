using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock Diagnostic", "2.9.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        // Runtime-confirmed MapInfo.No values for the four disabled maps.
        private static readonly int[] TargetMapIds = { 100, 101, 102, 103 };
        private static EventMapUnlockPlugin Instance;
        private Harmony _harmony;
        private static bool _dictionaryDumped;
        private static int _dictionarySearchCount;
        private static readonly HashSet<string> PatchedMethods = new HashSet<string>();

        private void Start()
        {
            Instance = this;
            Logger.LogInfo("[HS2EMU_290] Diagnostic plugin started. Unlocking maps 100-103; no event/loading behavior will be changed.");
            try
            {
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
                MethodInfo snapPostfix = typeof(EventMapUnlockPlugin).GetMethod("OnSnapTargetChangedPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                _harmony.Patch(setData, prefix: new HarmonyMethod(prefix));
                _harmony.Patch(snapChanged, postfix: new HarmonyMethod(snapPostfix));
                Logger.LogInfo("[HS2EMU_290] PATCH_OK SetData=" + setData);
                Logger.LogInfo("[HS2EMU_290] PATCH_OK OnSnapTargetChanged=" + snapChanged);

                InstallEventDiagnostics();
                TryDumpEventDictionary("plugin start");
            }
            catch (Exception ex)
            {
                Logger.LogError("[HS2EMU_290] PATCH_INSTALL_FAILED " + ex);
                if (_harmony != null) { _harmony.UnpatchSelf(); _harmony = null; }
            }
        }

        private void OnDestroy()
        {
            if (_harmony != null) { _harmony.UnpatchSelf(); _harmony = null; }
            if (Instance == this) Instance = null;
        }

        // Existing unlock behavior: only the UI enable/lock flags are changed.
        private static void SetDataPrefix(object __0, object __1, object __2)
        {
            try
            {
                int id;
                if (!TryGetMapId(__2, out id) || !IsTargetMap(id)) return;
                bool enabled = SetBooleanMember(__2, "isEnable", true);
                bool unlocked = SetBooleanMember(__2, "isLock", false);
                Log("[HS2EMU_290] MAP_ROW_PATCH id=" + id + " enableSet=" + enabled + " lockSet=" + unlocked);
            }
            catch (Exception ex) { LogError("SetData patch failed: " + ex); }
        }

        private static void OnSnapTargetChangedPostfix(object __instance, object __0, object __1)
        {
            try
            {
                object selected = ReadMember(__instance, "selectInfo");
                int id;
                if (!TryGetMapId(selected, out id) || !IsTargetMap(id)) return;
                object button = ReadMember(__instance, "btnStart");
                bool changed = button != null && SetBooleanMember(button, "interactable", true);
                Log("[HS2EMU_290] START_BUTTON id=" + id + " enabled=" + changed);
            }
            catch (Exception ex) { LogError("Snap patch failed: " + ex); }
        }

        // Observe the game's own event-selection functions. These patches only log arguments/results.
        private void InstallEventDiagnostics()
        {
            Type calcType = AccessTools.TypeByName("GlobalHS2Calc");
            if (calcType == null)
            {
                Logger.LogWarning("[HS2EMU_290] GlobalHS2Calc type not found; will still inspect the event dictionary when available.");
                return;
            }

            MethodInfo[] methods = calcType.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo method = methods[i];
                if (method == null) continue;
                string name = method.Name;
                if ((name != "SelectEvent" && name != "SelectMapID") || method.ReturnType.IsByRef || method.ContainsGenericParameters) continue;
                try
                {
                    MethodInfo postfix = method.ReturnType == typeof(void)
                        ? typeof(EventMapUnlockPlugin).GetMethod("SelectorVoidPostfix", BindingFlags.Static | BindingFlags.NonPublic)
                        : typeof(EventMapUnlockPlugin).GetMethod("SelectorResultPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                    _harmony.Patch(method, postfix: new HarmonyMethod(postfix));
                    string signature = method.ToString();
                    PatchedMethods.Add(signature);
                    Logger.LogInfo("[HS2EMU_290] EVENT_PATCH_OK " + signature);
                }
                catch (Exception ex) { Logger.LogWarning("[HS2EMU_290] EVENT_PATCH_FAILED " + method + " :: " + ex.Message); }
            }
            if (PatchedMethods.Count == 0)
                Logger.LogWarning("[HS2EMU_290] No SelectEvent/SelectMapID methods were patched. Check type/method names in this game build.");
        }

        private static void SelectorVoidPostfix(object[] __args, MethodBase __originalMethod)
        {
            LogSelector(__originalMethod, __args, null, false);
        }

        private static void SelectorResultPostfix(object[] __args, object __result, MethodBase __originalMethod)
        {
            LogSelector(__originalMethod, __args, __result, true);
        }

        private static void LogSelector(MethodBase method, object[] args, object result, bool hasResult)
        {
            try
            {
                string line = "[HS2EMU_290] SELECTOR " + method.Name + "(" + FormatArguments(args) + ")";
                if (hasResult) line += " => " + FormatValue(result);
                Log(line);
                TryDumpEventDictionary("after " + method.Name);
            }
            catch (Exception ex) { LogError("selector diagnostic failed: " + ex); }
        }

        private static string FormatArguments(object[] args)
        {
            if (args == null || args.Length == 0) return "";
            string s = "";
            for (int i = 0; i < args.Length; i++)
            {
                if (i != 0) s += ", ";
                s += i + "=" + FormatValue(args[i]);
            }
            return s;
        }

        // Search for Manager.Game.infoEventContentDic without hard-coding a private implementation type.
        private static void TryDumpEventDictionary(string reason)
        {
            if (_dictionaryDumped || _dictionarySearchCount >= 30) return;
            _dictionarySearchCount++;
            try
            {
                object dictionary = FindEventDictionary();
                if (dictionary == null)
                {
                    if (_dictionarySearchCount == 1 || _dictionarySearchCount == 10 || _dictionarySearchCount == 30)
                        Log("[HS2EMU_290] EVENT_DICTIONARY_NOT_READY attempt=" + _dictionarySearchCount + " reason=" + reason);
                    return;
                }

                _dictionaryDumped = true;
                Log("[HS2EMU_290] EVENT_DICTIONARY_FOUND type=" + dictionary.GetType().FullName + " reason=" + reason);
                IEnumerable enumerable = dictionary as IEnumerable;
                if (enumerable == null)
                {
                    Log("[HS2EMU_290] EVENT_DICTIONARY_NOT_ENUMERABLE " + dictionary.GetType().FullName);
                    return;
                }

                int count = 0;
                foreach (object pair in enumerable)
                {
                    object key = ReadMember(pair, "Key");
                    object value = ReadMember(pair, "Value");
                    object maps = FindMemberIgnoreCase(value, "goToFemaleMaps");
                    string line = "[HS2EMU_290] EVENT_ENTRY key=" + FormatValue(key) +
                        " valueType=" + (value == null ? "null" : value.GetType().FullName) +
                        " goToFemaleMaps=" + FormatCollection(maps);
                    Log(line);
                    if (maps == null && value != null) LogMapRelatedMembers(value);
                    count++;
                }
                Log("[HS2EMU_290] EVENT_DICTIONARY_END entries=" + count);
            }
            catch (Exception ex) { LogError("event dictionary inspection failed: " + ex); }
        }

        private static object FindEventDictionary()
        {
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int a = 0; a < assemblies.Length; a++)
            {
                Type[] types;
                try { types = assemblies[a].GetTypes(); }
                catch (ReflectionTypeLoadException ex) { types = ex.Types; }
                catch { continue; }
                if (types == null) continue;

                for (int t = 0; t < types.Length; t++)
                {
                    Type type = types[t];
                    if (type == null) continue;
                    string typeName = type.FullName ?? type.Name;
                    if (typeName.IndexOf("Manager", StringComparison.OrdinalIgnoreCase) < 0 &&
                        typeName.IndexOf("Game", StringComparison.OrdinalIgnoreCase) < 0) continue;

                    object direct = GetStaticMember(type, "infoEventContentDic");
                    if (direct != null) return direct;

                    object owner = GetStaticMember(type, "Game");
                    if (owner == null) owner = GetStaticMember(type, "Instance");
                    if (owner == null) owner = GetStaticMember(type, "instance");
                    if (owner != null)
                    {
                        object nested = FindMemberIgnoreCase(owner, "infoEventContentDic");
                        if (nested != null) return nested;
                    }
                }
            }
            return null;
        }

        private static object GetStaticMember(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.FlattenHierarchy;
            FieldInfo field = type.GetField(name, flags);
            if (field != null) { try { return field.GetValue(null); } catch { } }
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.CanRead) { try { return property.GetValue(null, null); } catch { } }
            return null;
        }

        private static void LogMapRelatedMembers(object value)
        {
            Type type = value.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].Name.IndexOf("map", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    fields[i].Name.IndexOf("event", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    object member = null;
                    try { member = fields[i].GetValue(value); } catch { }
                    Log("[HS2EMU_290] EVENT_MEMBER " + fields[i].Name + "=" + FormatCollection(member));
                }
            }
            PropertyInfo[] properties = type.GetProperties(flags);
            for (int i = 0; i < properties.Length; i++)
            {
                if (!properties[i].CanRead) continue;
                if (properties[i].Name.IndexOf("map", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    properties[i].Name.IndexOf("event", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    object member = null;
                    try { member = properties[i].GetValue(value, null); } catch { }
                    Log("[HS2EMU_290] EVENT_MEMBER " + properties[i].Name + "=" + FormatCollection(member));
                }
            }
        }

        private static object FindMemberIgnoreCase(object instance, string name)
        {
            if (instance == null) return null;
            Type type = instance.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo[] fields = type.GetFields(flags);
            for (int i = 0; i < fields.Length; i++)
                if (string.Equals(fields[i].Name, name, StringComparison.OrdinalIgnoreCase))
                    try { return fields[i].GetValue(fields[i].IsStatic ? null : instance); } catch { }
            PropertyInfo[] properties = type.GetProperties(flags);
            for (int i = 0; i < properties.Length; i++)
                if (string.Equals(properties[i].Name, name, StringComparison.OrdinalIgnoreCase) && properties[i].CanRead)
                    try { return properties[i].GetValue(properties[i].GetGetMethod(true).IsStatic ? null : instance, null); } catch { }
            return null;
        }

        private static string FormatCollection(object value)
        {
            if (value == null) return "<null>";
            IEnumerable enumerable = value as IEnumerable;
            if (enumerable == null || value is string) return FormatValue(value);
            string result = "[";
            int count = 0;
            foreach (object item in enumerable)
            {
                if (count > 0) result += ",";
                result += FormatValue(item);
                count++;
                if (count >= 100) { result += ",..."; break; }
            }
            return result + "]";
        }

        private static string FormatValue(object value)
        {
            if (value == null) return "null";
            Type type = value.GetType();
            if (type.IsPrimitive || value is string || value is decimal || type.IsEnum) return Convert.ToString(value);
            string[] candidates = { "No", "mapNo", "mapID", "id", "ID", "eventNo", "eventID" };
            for (int i = 0; i < candidates.Length; i++)
            {
                object member = ReadMember(value, candidates[i]);
                if (member != null && (member.GetType().IsPrimitive || member is string || member.GetType().IsEnum))
                    return type.Name + "{" + candidates[i] + "=" + Convert.ToString(member) + "}";
            }
            return type.Name;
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
            Type type = instance.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo field = type.GetField(name, flags);
            if (field != null) { try { return field.GetValue(field.IsStatic ? null : instance); } catch { } }
            PropertyInfo property = type.GetProperty(name, flags);
            if (property != null && property.CanRead)
            {
                try { return property.GetValue(property.GetGetMethod(true).IsStatic ? null : instance, null); } catch { }
            }
            return null;
        }

        private static bool SetBooleanMember(object instance, string name, bool value)
        {
            if (instance == null) return false;
            FieldInfo field = AccessTools.Field(instance.GetType(), name);
            if (field != null && field.FieldType == typeof(bool)) { field.SetValue(instance, value); return true; }
            PropertyInfo property = AccessTools.Property(instance.GetType(), name);
            if (property != null && property.CanWrite && property.PropertyType == typeof(bool))
            { property.SetValue(instance, value, null); return true; }
            return false;
        }

        private static bool IsTargetMap(int id)
        {
            for (int i = 0; i < TargetMapIds.Length; i++) if (TargetMapIds[i] == id) return true;
            return false;
        }

        private static void Log(string message)
        {
            if (Instance != null) Instance.Logger.LogInfo(message);
        }

        private static void LogError(string message)
        {
            if (Instance != null) Instance.Logger.LogError("[HS2EMU_290] " + message);
        }
    }
}
