using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using BepInEx;
using HarmonyLib;

namespace HS2EventMapUnlock
{
    [BepInPlugin("com.sanqiaixiayu.hs2.eventmapunlock", "HS2 Event Map Unlock Inspector", "3.0.0")]
    [BepInProcess("HoneySelect2")]
    public sealed class EventMapUnlockPlugin : BaseUnityPlugin
    {
        private static EventMapUnlockPlugin Instance;
        private Harmony harmony;
        private static readonly int[] TargetMaps = { 100, 101, 102, 103 };
        private static readonly HashSet<string> Dumped = new HashSet<string>();
        private static readonly Dictionary<short, OpCode> OpCodesByValue = BuildOpCodeMap();

        private void Start()
        {
            Instance = this;
            Log("START 3.0.0; diagnostic-only selector inspection; original start callback is not modified.");
            try
            {
                Type rowType = AccessTools.TypeByName("LobbyMapSelectInfoComponent");
                Type controllerType = AccessTools.TypeByName("LobbyMapSelectInfoScrollController");
                Type calcType = AccessTools.TypeByName("GlobalHS2Calc");
                Type uiType = AccessTools.TypeByName("HS2.LobbyMapSelectUI");
                if (rowType == null || controllerType == null) throw new TypeLoadException("Map UI types not found.");
                harmony = new Harmony("com.sanqiaixiayu.hs2.eventmapunlock");
                MethodInfo setData = AccessTools.Method(rowType, "SetData");
                MethodInfo snap = AccessTools.Method(controllerType, "OnSnapTargetChanged");
                harmony.Patch(setData, prefix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("SetDataPrefix", BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(snap, postfix: new HarmonyMethod(typeof(EventMapUnlockPlugin).GetMethod("SnapPostfix", BindingFlags.Static | BindingFlags.NonPublic)));
                Log("PATCH_OK SetData=" + setData);
                Log("PATCH_OK OnSnapTargetChanged=" + snap);
                if (calcType != null) PatchSelectors(calcType);
                else Log("WARN GlobalHS2Calc not found");
                if (uiType != null) DumpTypeMethods(uiType, "Start", "OnClick", "Map", "Event");
                else Log("WARN HS2.LobbyMapSelectUI not found by exact name; scanning matching types");
                ScanLikelyUiTypes();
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
                if (Array.IndexOf(TargetMaps, id) < 0) return;
                Write(__2, "isEnable", true); Write(__2, "isLock", false);
            }
            catch (Exception e) { Log("SETDATA_ERROR " + e.Message); }
        }

        private static void SnapPostfix(object __instance)
        {
            try
            {
                object selected = Read(__instance, "selectInfo");
                object info = Read(selected, "info");
                int id = ToInt(Read(info, "No"), -1);
                if (Array.IndexOf(TargetMaps, id) < 0) return;
                object button = Read(__instance, "btnStart");
                Write(button, "interactable", true);
            }
            catch (Exception e) { Log("SNAP_ERROR " + e.Message); }
        }

        private void PatchSelectors(Type type)
        {
            Type[] nestedTypes = type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic);
            for (int n = 0; n < nestedTypes.Length; n++)
                if (nestedTypes[n].Name.IndexOf("CharaInfo", StringComparison.OrdinalIgnoreCase) >= 0)
                    DumpTypeMethods(nestedTypes[n], "Select", "Map", "Event");
            MethodInfo[] methods = type.GetMethods(BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            for (int i = 0; i < methods.Length; i++)
            {
                MethodInfo m = methods[i];
                if (m.Name != "SelectEvent" && m.Name != "SelectMapID") continue;
                try
                {
                    MethodInfo post = typeof(EventMapUnlockPlugin).GetMethod("SelectorPostfix", BindingFlags.Static | BindingFlags.NonPublic);
                    harmony.Patch(m, postfix: new HarmonyMethod(post));
                    Log("SELECTOR_PATCH_OK " + m);
                    DumpMethod(m, "SELECTOR_METHOD");
                }
                catch (Exception e) { Log("SELECTOR_PATCH_FAIL " + m + " :: " + e.Message); }
            }
        }

        private static void SelectorPostfix(object[] __args, MethodBase __originalMethod)
        {
            try
            {
                StringBuilder b = new StringBuilder();
                b.Append("SELECTOR_AFTER ").Append(__originalMethod).Append(" args=");
                if (__args != null)
                    for (int i = 0; i < __args.Length; i++)
                    {
                        if (i > 0) b.Append(" | ");
                        b.Append(i).Append(':').Append(Describe(__args[i], 0));
                    }
                Log(b.ToString());
            }
            catch (Exception e) { Log("SELECTOR_LOG_ERROR " + e); }
        }

        private void ScanLikelyUiTypes()
        {
            Assembly asm = typeof(BaseUnityPlugin).Assembly;
            Assembly[] all = AppDomain.CurrentDomain.GetAssemblies();
            for (int a = 0; a < all.Length; a++)
            {
                Type[] types;
                try { types = all[a].GetTypes(); }
                catch (ReflectionTypeLoadException e) { types = e.Types; }
                catch { continue; }
                if (types == null) continue;
                for (int i = 0; i < types.Length; i++)
                {
                    Type t = types[i]; if (t == null) continue;
                    string n = t.FullName ?? t.Name;
                    if (n.IndexOf("LobbyMapSelectUI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        n.IndexOf("MapSelect", StringComparison.OrdinalIgnoreCase) >= 0)
                        DumpTypeMethods(t, "Start", "b__", "Select", "Event", "Map");
                }
            }
        }

        private void DumpTypeMethods(Type type, params string[] filters)
        {
            if (type == null) return;
            Log("TYPE_FOUND " + type.FullName);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            MethodInfo[] ms = type.GetMethods(flags);
            for (int i = 0; i < ms.Length; i++)
            {
                string n = ms[i].Name;
                bool match = false;
                for (int f = 0; f < filters.Length; f++)
                    if (n.IndexOf(filters[f], StringComparison.OrdinalIgnoreCase) >= 0) { match = true; break; }
                if (match) DumpMethod(ms[i], "UI_METHOD");
            }
            FieldInfo[] fs = type.GetFields(flags);
            for (int i = 0; i < fs.Length; i++)
                if (fs[i].Name.IndexOf("map", StringComparison.OrdinalIgnoreCase) >= 0 || fs[i].Name.IndexOf("event", StringComparison.OrdinalIgnoreCase) >= 0 || fs[i].Name.IndexOf("scroll", StringComparison.OrdinalIgnoreCase) >= 0)
                    Log("UI_FIELD " + type.FullName + "." + fs[i].Name + " : " + fs[i].FieldType.FullName);
        }

        private void DumpMethod(MethodInfo m, string prefix)
        {
            if (m == null) return;
            string key = m.Module.ModuleVersionId + ":" + m.MetadataToken;
            if (!Dumped.Add(key)) return;
            ParameterInfo[] ps = m.GetParameters();
            StringBuilder sig = new StringBuilder();
            sig.Append(prefix).Append(" ").Append(m.DeclaringType.FullName).Append("::").Append(m.Name).Append("(");
            for (int i = 0; i < ps.Length; i++) { if (i > 0) sig.Append(", "); sig.Append(ps[i].ParameterType.FullName).Append(" ").Append(ps[i].Name); }
            sig.Append(") -> ").Append(m.ReturnType.FullName);
            Log(sig.ToString());
            try
            {
                MethodBody body = m.GetMethodBody();
                if (body == null) { Log("IL <no body>"); return; }
                byte[] il = body.GetILAsByteArray();
                if (il == null) { Log("IL <null>"); return; }
                Log("IL_BYTES " + BitConverter.ToString(il));
                Log("IL_DECODED " + DecodeIL(m, il));
                IList<LocalVariableInfo> locals = body.LocalVariables;
                for (int i = 0; i < locals.Count; i++) Log("IL_LOCAL " + i + " " + locals[i].LocalType.FullName);
            }
            catch (Exception e) { Log("IL_ERROR " + e.Message); }
        }

        private static string DecodeIL(MethodInfo method, byte[] il)
        {
            StringBuilder s = new StringBuilder(); int p = 0;
            while (p < il.Length)
            {
                int offset = p; short code = il[p++];
                if (code == 0xFE && p < il.Length) code = (short)(0xFE00 | il[p++]);
                OpCode op; if (!OpCodesByValue.TryGetValue(code, out op)) { s.Append("IL_" + offset.ToString("X4") + " <unknown>;"); break; }
                s.Append("IL_").Append(offset.ToString("X4")).Append(' ').Append(op.Name);
                int size = 0; object operand = null;
                switch (op.OperandType)
                {
                    case OperandType.ShortInlineI: size = 1; if (p + size <= il.Length) operand = (sbyte)il[p]; break;
                    case OperandType.InlineI: case OperandType.InlineBrTarget: case OperandType.InlineField: case OperandType.InlineMethod: case OperandType.InlineSig: case OperandType.InlineString: case OperandType.InlineTok: case OperandType.InlineType: case OperandType.ShortInlineR: size = 4; if (p + size <= il.Length) operand = BitConverter.ToInt32(il, p); break;
                    case OperandType.InlineI8: case OperandType.InlineR: size = 8; if (p + size <= il.Length) operand = BitConverter.ToInt64(il, p); break;
                    case OperandType.ShortInlineBrTarget: size = 1; if (p + size <= il.Length) operand = (sbyte)il[p]; break;
                    case OperandType.InlineSwitch:
                        if (p + 4 <= il.Length) { int c = BitConverter.ToInt32(il, p); size = 4 + Math.Max(0, c) * 4; operand = "switch[" + c + "]"; } break;
                    case OperandType.ShortInlineVar: size = 1; if (p < il.Length) operand = il[p]; break;
                    case OperandType.InlineVar: size = 2; if (p + 2 <= il.Length) operand = BitConverter.ToUInt16(il, p); break;
                }
                if (size > 0)
                {
                    if (operand != null && (op.OperandType == OperandType.InlineMethod || op.OperandType == OperandType.InlineField || op.OperandType == OperandType.InlineType || op.OperandType == OperandType.InlineTok || op.OperandType == OperandType.InlineString))
                    {
                        try { int token = Convert.ToInt32(operand); operand = ResolveToken(method, token); } catch { }
                    }
                    s.Append(' ').Append(operand ?? "?"); p += size;
                }
                s.Append("; ");
            }
            return s.ToString();
        }

        private static string ResolveToken(MethodInfo m, int token)
        {
            try { return m.Module.ResolveMember(token, GetTypeArgs(m), GetMethodArgs(m)).ToString(); }
            catch { try { return m.Module.ResolveString(token); } catch { return "token=0x" + token.ToString("X8"); } }
        }
        private static Type[] GetTypeArgs(MethodInfo m) { try { return m.DeclaringType.GetGenericArguments(); } catch { return null; } }
        private static Type[] GetMethodArgs(MethodInfo m) { try { return m.IsGenericMethod ? m.GetGenericArguments() : null; } catch { return null; } }

        private static string Describe(object value, int depth)
        {
            if (value == null) return "null";
            if (value is string) return "\"" + value + "\"";
            Type t = value.GetType();
            if (t.IsPrimitive || t.IsEnum || value is decimal) return Convert.ToString(value);
            if (depth > 1) return t.Name;
            IEnumerable en = value as IEnumerable;
            if (en != null)
            {
                StringBuilder list = new StringBuilder("["); int count = 0;
                foreach (object item in en) { if (count > 0) list.Append(','); list.Append(Describe(item, depth + 1)); if (++count >= 120) { list.Append(",..."); break; } }
                list.Append(']'); return t.Name + list.ToString();
            }
            StringBuilder b = new StringBuilder(t.FullName + "{");
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo[] fields = t.GetFields(f); bool first = true;
            for (int i = 0; i < fields.Length; i++)
            {
                if (fields[i].IsStatic) continue;
                if (!first) b.Append(','); first = false;
                try { b.Append(fields[i].Name).Append('=').Append(Describe(fields[i].GetValue(value), depth + 1)); } catch { b.Append(fields[i].Name).Append("=<error>"); }
            }
            PropertyInfo[] props = t.GetProperties(f);
            for (int i = 0; i < props.Length; i++)
            {
                if (!props[i].CanRead || props[i].GetIndexParameters().Length != 0 || props[i].GetGetMethod(true).IsStatic) continue;
                if (!first) b.Append(','); first = false;
                try { b.Append(props[i].Name).Append('=').Append(Describe(props[i].GetValue(value, null), depth + 1)); } catch { b.Append(props[i].Name).Append("=<error>"); }
            }
            return b.Append('}').ToString();
        }

        private static object Read(object obj, string name)
        {
            if (obj == null) return null;
            Type t = obj.GetType(); const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fi = t.GetField(name, f); if (fi != null) try { return fi.GetValue(obj); } catch { }
            PropertyInfo pi = t.GetProperty(name, f); if (pi != null && pi.CanRead) try { return pi.GetValue(obj, null); } catch { }
            return null;
        }
        private static bool Write(object obj, string name, object value)
        {
            if (obj == null) return false;
            Type t = obj.GetType(); const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            FieldInfo fi = t.GetField(name, f); if (fi != null && fi.FieldType == value.GetType()) { fi.SetValue(obj, value); return true; }
            PropertyInfo pi = t.GetProperty(name, f); if (pi != null && pi.CanWrite && pi.PropertyType == value.GetType()) { pi.SetValue(obj, value, null); return true; }
            return false;
        }
        private static int ToInt(object o, int fallback) { try { return Convert.ToInt32(o); } catch { return fallback; } }
        private static Dictionary<short, OpCode> BuildOpCodeMap()
        {
            Dictionary<short, OpCode> d = new Dictionary<short, OpCode>();
            FieldInfo[] fs = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static);
            for (int i = 0; i < fs.Length; i++) if (fs[i].FieldType == typeof(OpCode)) { OpCode op = (OpCode)fs[i].GetValue(null); d[op.Value] = op; }
            return d;
        }
        private static void Log(string s) { if (Instance != null) Instance.Logger.LogInfo("[HS2EMU_300] " + s); }
    }
}
