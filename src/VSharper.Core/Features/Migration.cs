using static KK_Plugins.MaterialEditor.MaterialEditorCharaController;
using static TexFac.Buffered.TextureFactory;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using KK_Plugins.MaterialEditor;
using MaterialEditorAPI;
using System.Xml.Linq;
using KKAPI.Utilities;
using System.Linq;
using System.Text;
using Common.Core;
using UnityEngine;
using HarmonyLib;
using KK_Plugins;
using System;
using UniRx;

namespace VSharper.Features {
    public class Migration {
        /// <summary>
        /// Config - From - To - Migration rules
        /// </summary>
        internal static Dictionary<string, Dictionary<string, Dictionary<string, Migration>>> migrations = 
            new Dictionary<string, Dictionary<string, Dictionary<string, Migration>>>();
        private static AssetBundle _shaderAB = null;
        internal static AssetBundle ShaderAB {
            get {
                if (_shaderAB == null) {
                    _shaderAB = AssetBundle.LoadFromMemory(ResourceUtils.GetEmbeddedResource("vsharper_shaders.unity3d"));
                }
                return _shaderAB;
            }
        }

        public string From { get; private set; }
        public string To { get; private set; }
        public List<MigrationFormula> Formulas { get; private set; } = new List<MigrationFormula>();

        public Migration(XElement root) : this(root, null, null, false) {}
        public Migration(XElement root, Dictionary<string, Dictionary<string, Migration>> imports)
            : this(root, imports, null, false) {}
        public Migration(XElement root, Dictionary<string, Migration> templates)
            : this(root, null, templates, false) {}
        public Migration(XElement root, Dictionary<string, Dictionary<string, Migration>> imports, Dictionary<string, Migration> templates)
            : this(root, imports, templates, false) {}

        internal Migration(XElement root, Dictionary<string, Dictionary<string, Migration>> imports, Dictionary<string, Migration> templates, bool isTemplate) {
            if (root == null) throw new ArgumentNullException("Null element given in Migration constructor!");

            string nodeType = isTemplate ? "Template" : "Rule";
            if (!isTemplate) {
                From = root.Attribute("From")?.Value;
                if (From == null || From == "")
                    throw new ArgumentException($"No \"From\" specified in {nodeType} node!");
                To = root.Attribute("To")?.Value;
                if (To == null || To == "")
                    throw new ArgumentException($"No \"To\" specified in {nodeType} node!");
            } else {
                From = "-";
                To = "-";
            }

            var dicForms = new Dictionary<string, MigrationFormula>();
            var importElements = root.Elements("Import");
            if (importElements != null) {
                foreach (var import in importElements) {
                    string impFrom = import.Attribute("From")?.Value;
                    bool isFrom = impFrom != null && impFrom != "";
                    string impTo = import.Attribute("To")?.Value;
                    bool isTo = impTo != null && impTo != "";
                    string name = import.Attribute("Name")?.Value;
                    bool isName = name != null && name != "";

                    if (!isName && (!isFrom || !isTo))
                        throw new ArgumentException($"Import node has to specify a Template's 'Name' or 'From' + 'To' from an earlier Migration!");
                    if (isName && (isFrom || isTo))
                        throw new ArgumentException($"Import node has to specify either a Template's 'Name' or 'From' + 'To' from an earlier Migration, not both!");

                    if (imports != null && isFrom && isTo)
                        if (imports.TryGetValue(impFrom, out var dic))
                            if (dic.TryGetValue(impTo, out var impMig)) {
                                foreach (var f in impMig.Formulas)
                                    dicForms[f.Name] = f;
                                continue;
                            }
                    if (templates != null && isName)
                        if (templates.TryGetValue(name, out var template)) {
                            foreach (var f in template.Formulas)
                                dicForms[f.Name] = f;
                            continue;
                        }

                    if (impFrom != null && impTo != null)
                        throw new ArgumentException($"Couldn't find Migration from '{impFrom}' to '{impTo}' for Import!");
                    if (name != null)
                        throw new ArgumentException($"Couldn't find Template named '{name}' for Import!");
                }
            }
            
            var propertyElements = root.Elements("Rule");
            if (propertyElements != null) {
                foreach (var rule in propertyElements) {
                    string name = rule.Attribute("Name")?.Value;
                    if (name == null || name == "")
                        throw new ArgumentException($"No \"Name\" specified in {nodeType} Rule node " +
                            $"from \"{From}\" to \"{To}\"!");

                    string rawType = rule.Attribute("Type")?.Value;
                    if (rawType == null || rawType == "")
                        throw new ArgumentException($"No \"Type\" specified in {nodeType} Rule node for \"{name}\"" +
                            $" from \"{From}\" to \"{To}\"!");
                    FormulaType type;
                    try {
                        type = VSharper.EnumParser<FormulaType>(rawType);
                    } catch {
                        throw new ArgumentException($"Invalid \"Type\" specified in {nodeType} Rule node for \"{name}\"" +
                            $" from \"{From}\" to \"{To}\"!");
                    }

                    string rawFormula = rule.Attribute("Formula")?.Value;
                    if (rawFormula == null || rawFormula == "")
                        throw new ArgumentException($"No \"Formula\" specified in {nodeType} Rule node for \"{name}\"" +
                            $" from \"{From}\" to \"{To}\"!");

                    dicForms[name] = new MigrationFormula(name, type, rawFormula);
                }
            }

            if (dicForms.Count == 0)
                throw new ArgumentException($"No Rule nodes defined in {nodeType} from \"{From}\" to \"{To}\"!");
            Formulas = dicForms.Values.ToList();
        }

        public class MigrationFormula {
            internal const RegexOptions regOpt =
                RegexOptions.Singleline |
                RegexOptions.ExplicitCapture |
                RegexOptions.IgnoreCase;
            internal const string patNext = @"[^()\s]+|\((?:[^()]*|\((?:[^()]*|\([^()]*\))\))*\)";
            internal static readonly Dictionary<NodeType, string> patterns = new Dictionary<NodeType, string> {
                { NodeType.Literal, @"^(#?[a-zA-Z]+\w*|true|false|-?\d+(\.\d+)?)$" },
                { NodeType.Property, @"^_[\w\-]+$" },
                { NodeType.Method, @"^\(.+\)$" }
            };
            private readonly Dictionary<Node, object> evalCache = new Dictionary<Node, object>();

            public string Name { get; private set; }
            public FormulaType Type { get; private set; }
            public Node Root { get; private set; }

            public MigrationFormula(string name, FormulaType type, string text) {
                Name = name;
                Type = type;

                if (text.Where(c => c == '(').Count() != text.Where(c => c == ')').Count())
                    throw new ArgumentException($"Unbalanced parentheses in '{name}' formula: " + text);

                text = Regex.Replace(text, @"\s+", " ");
                Root = Node.MakeNode(this, text);

                switch (type) {
                    case FormulaType.Float:
                        if (Root.ValueType != NodeValueType.Float)
                            throw new ArgumentException($"Invalid formula type for \"{Name}\", got {Root.ValueType}, expected Float!");
                        break;
                    case FormulaType.Color:
                        if (Root.ValueType != NodeValueType.Color)
                            throw new ArgumentException($"Invalid formula type for \"{Name}\", got {Root.ValueType}, expected Color!");
                        break;
                    case FormulaType.Vector:
                        if (Root.ValueType != NodeValueType.Vector)
                            throw new ArgumentException($"Invalid formula type for \"{Name}\", got {Root.ValueType}, expected Vector!");
                        break;
                    case FormulaType.Texture:
                        if (Root.ValueType != NodeValueType.Texture)
                            throw new ArgumentException($"Invalid formula type for \"{Name}\", got {Root.ValueType}, expected Texture!");
                        break;
                    case FormulaType.TexST:
                        if (Root.ValueType != NodeValueType.Vector)
                            throw new ArgumentException($"Invalid formula type for \"{Name}\", got {Root.ValueType}, expected Vector!");
                        break;
                    case FormulaType.Keyword:
                        if (Root.ValueType != NodeValueType.Boolean)
                            throw new ArgumentException($"Invalid formula type for \"{Name}\", got {Root.ValueType}, expected Boolean!");
                        break;
                    default:
                        throw new NotImplementedException("Missing FormulaType branch!");
                }
            }

            public object Evaluate(Material mat) {
                evalCache.Clear();
                return Root.Evaluate(mat);
            }
            public T Evaluate<T>(Material mat) {
                evalCache.Clear();
                return (T)Root.Evaluate(mat);
            }

            public abstract class Node {
                public MigrationFormula Formula { get; protected set; }
                public List<Node> Children { get; protected set; }
                public NodeType Type { get; protected set; }
                public NodeValueType ValueType { get; protected set; }
                public string Raw { get; protected set; }

                public abstract object Evaluate(Material source);

                public static Node MakeNode(MigrationFormula f, string text) {
                    // Log.Debug("Making new node: " + text);
                    foreach (var kvp in patterns) {
                        if (Regex.IsMatch(text.Trim(), kvp.Value, regOpt)) {
                            return kvp.Key switch {
                                NodeType.Literal => new Literal(f, text),
                                NodeType.Property => new Property(f, text),
                                NodeType.Method => new Method(f, text),
                                _ => throw new NotImplementedException("Missing node type implementation!"),
                            };
                        }
                    }
                    throw new ArgumentException("Input didn't match any known pattern:\n" + text);
                }

                protected static string ParseNextNode(string text) {
                    if (text == null) return null;
                    
                    int depth = 0;
                    var sb = new StringBuilder();
                    foreach (char c in text) {
                        if (c == '(') {
                            if (sb.ToString().Trim().Length > 0 && depth == 0)
                                return sb.ToString();
                            depth++;
                        }
                        if (c == ')') {
                            depth--;
                        }

                        sb.Append(c);

                        if (c == ')' && depth == 0) {
                            return sb.ToString();
                        }
                        if (Regex.IsMatch(c.ToString(), @"\s")) {
                            if (sb.ToString().Trim().Length > 0 && depth == 0)
                                return sb.ToString();
                        }
                    }

                    if (depth == 0)
                        return sb.ToString();
                    return null;
                }
            }

            public class Property : Node {
                public Property(MigrationFormula f, string rawText) {
                    Formula = f;
                    Type = NodeType.Property;
                    Raw = rawText.Trim();

                    switch (Formula.Type) {
                        case FormulaType.Float:
                            ValueType = NodeValueType.Float;
                            break;
                        case FormulaType.Keyword:
                            ValueType = NodeValueType.Boolean;
                            break;
                        case FormulaType.Color:
                            ValueType = NodeValueType.Color;
                            break;
                        case FormulaType.Vector:
                        case FormulaType.TexST:
                            ValueType = NodeValueType.Vector;
                            break;
                        case FormulaType.Texture:
                            ValueType = NodeValueType.Texture;
                            break;
                    }

                    if (!Regex.IsMatch(Raw, patterns[NodeType.Property], regOpt))
                        throw new ArgumentException($"Property \"{Raw}\" is malformed!");
                }

                public override object Evaluate(Material source) {
                    return Evaluate(source, Formula.Type);
                }

                public object Evaluate(Material source, FormulaType type) {
                    switch (type) {
                        case FormulaType.Float:
                            if (source.HasProperty(Raw))
                                return source.GetFloat(Raw);
                            return null;
                        case FormulaType.Color:
                            if (source.HasProperty(Raw))
                                return source.GetColor(Raw);
                            return null;
                        case FormulaType.Vector:
                            if (source.HasProperty(Raw))
                                return source.GetVector(Raw);
                            return null;
                        case FormulaType.Texture:
                            if (source.HasProperty(Raw))
                                return source.GetTexture(Raw);
                            return null;
                        case FormulaType.TexST:
                            if (source.HasProperty(Raw)) {
                                Vector2 s = source.GetTextureScale(Raw);
                                Vector2 t = source.GetTextureOffset(Raw);
                                return new Vector4(s.x, s.y, t.x, t.y);
                            }
                            return null;
                        case FormulaType.Keyword:
                            return source.IsKeywordEnabled(Raw);
                    }
                    throw new NotImplementedException(type.ToString());
                }
            }

            public class Literal : Node {
                private static readonly Dictionary<string, Color> colMacros = new Dictionary<string, Color> {
                    { @"^#clear$", Color.clear },
                    { @"^#red$", Color.red },
                    { @"^#green$", Color.green },
                    { @"^#blue$", Color.blue },
                    { @"^#black$", Color.black },
                    { @"^#white$", Color.white },
                    { @"^#gray$", Color.gray },
                    { @"^#grey$", Color.gray },
                    { @"^#cyan$", Color.cyan },
                    { @"^#magenta$", Color.magenta },
                    { @"^#yellow$", /*Color.yellow*/ new Color(1, 1, 0, 1) } // Apparently Color.yellow is just wrong
                };

                private static readonly Dictionary<string, Texture> texMacros = new Dictionary<string, Texture> {
                    { @"^#t_clear$", Create(1,1).BackgroundColor(Color.clear).ToTexture2D() },
                    { @"^#t_red$", Create(1,1).BackgroundColor(Color.red).ToTexture2D() },
                    { @"^#t_green$", Create(1,1).BackgroundColor(Color.green).ToTexture2D() },
                    { @"^#t_blue$", Create(1,1).BackgroundColor(Color.blue).ToTexture2D() },
                    { @"^#t_black$", Texture2D.blackTexture },
                    { @"^#t_white$", Texture2D.whiteTexture },
                    { @"^#t_gray$", Create(1,1).BackgroundColor(Color.gray).ToTexture2D() },
                    { @"^#t_grey$", Create(1,1).BackgroundColor(Color.gray).ToTexture2D() },
                    { @"^#t_cyan$", Create(1,1).BackgroundColor(Color.cyan).ToTexture2D() },
                    { @"^#t_magenta$", Create(1,1).BackgroundColor(Color.magenta).ToTexture2D() },
                    { @"^#t_yellow$", Create(1,1).BackgroundColor(new Color(1, 1, 0, 1)).ToTexture2D() },
                };

                private static readonly Dictionary<string, Vector4> vecMacros = new Dictionary<string, Vector4> {
                    { @"^#v_zero$",    Vector4.zero },
                    { @"^#v_0$",   new Vector4(0, 0, 0, 0) },
                    { @"^#v_x$",   new Vector4(1, 0, 0, 0) },
                    { @"^#v_y$",   new Vector4(0, 1, 0, 0) },
                    { @"^#v_xy$",  new Vector4(1, 1, 0, 0) },
                    { @"^#v_z$",   new Vector4(0, 0, 1, 0) },
                    { @"^#v_xz$",  new Vector4(1, 0, 1, 0) },
                    { @"^#v_yz$",  new Vector4(0, 1, 1, 0) },
                    { @"^#v_xyz$", new Vector4(1, 1, 1, 0) },
                    { @"^#v_w$",   new Vector4(0, 0, 0, 1) },
                    { @"^#v_xw$",  new Vector4(1, 0, 0, 1) },
                    { @"^#v_yw$",  new Vector4(0, 1, 0, 1) },
                    { @"^#v_xyw$", new Vector4(1, 1, 0, 1) },
                    { @"^#v_zw$",  new Vector4(0, 0, 1, 1) },
                    { @"^#v_xzw$", new Vector4(1, 0, 1, 1) },
                    { @"^#v_yzw$", new Vector4(0, 1, 1, 1) },
                    { @"^#v_xyzw$",new Vector4(1, 1, 1, 1) },
                    { @"^#v_1$",   new Vector4(1, 1, 1, 1) },
                    { @"^#v_one$",     Vector4.one },
                };

                private static readonly Dictionary<string, KeyValuePair<NodeValueType, object>> oddMacros = new Dictionary<string, KeyValuePair<NodeValueType, object>> {
                    { @"^phi$", new KeyValuePair<NodeValueType, object>(NodeValueType.Float, 1.618033988f) },
                    { @"^pi$", new KeyValuePair<NodeValueType, object>(NodeValueType.Float, 3.14159265358979f) },
                    { @"^eps$", new KeyValuePair<NodeValueType, object>(NodeValueType.Float, 1E-06f) },
                    { @"^e$", new KeyValuePair<NodeValueType, object>(NodeValueType.Float, 2.718281828f) },
                    { @"^(null|nil)$", new KeyValuePair<NodeValueType, object>(NodeValueType.Float, null) },
                };

                private readonly object value;

                public Literal(MigrationFormula f, string rawText) {
                    Formula = f;
                    Type = NodeType.Literal;
                    Raw = rawText.Trim();

                    if (!Regex.IsMatch(Raw, patterns[NodeType.Literal], regOpt))
                        throw new ArgumentException($"Literal \"{Raw}\" is malformed!");

                    foreach (var kvp in colMacros)
                        if (Regex.IsMatch(Raw, kvp.Key, regOpt)) {
                            value = kvp.Value;
                            ValueType = NodeValueType.Color;
                            return;
                        }
                    foreach (var kvp in texMacros)
                        if (Regex.IsMatch(Raw, kvp.Key, regOpt)) {
                            value = kvp.Value;
                            ValueType = NodeValueType.Texture;
                            return;
                        }
                    foreach (var kvp in vecMacros)
                        if (Regex.IsMatch(Raw, kvp.Key, regOpt)) {
                            value = kvp.Value;
                            ValueType = NodeValueType.Vector;
                            return;
                        }
                    foreach (var kvp in oddMacros)
                        if (Regex.IsMatch(Raw, kvp.Key, regOpt)) {
                            value = kvp.Value.Value;
                            ValueType = kvp.Value.Key;
                            return;
                        }
                    if (Regex.IsMatch(Raw, @"^true$", regOpt)) {
                        value = true;
                        ValueType = NodeValueType.Boolean;
                        return;
                    }
                    if (Regex.IsMatch(Raw, @"^false$", regOpt)) {
                        value = false;
                        ValueType = NodeValueType.Boolean;
                        return;
                    }
                    if  (float.TryParse(Raw, System.Globalization.NumberStyles.Float, 
                            System.Globalization.CultureInfo.InvariantCulture, out float val)) {
                        value = val;
                        ValueType = NodeValueType.Float;
                        return;
                    }
                    throw new ArgumentException($"Literal \"{Raw}\" could not be parsed!");
                }

                public override object Evaluate(Material _) {
                    return value;
                }
            }

            public class Method : Node {
                private readonly static List<IMethodFunc> funcs = new List<IMethodFunc> { 
                    new Add(), new Subtract(), new Multiply(), new Divide(),
                    new Min(), new Max(), new Clamp(), new Floor(), new Ceiling(), new Round(),
                    new Power(), new Logarithm(), new Modulo(), new Root(), new Abs(),
                    new Or(), new And(), new Not(),
                    new Num(), new Col(), new Vec(), new Tex(), new Bool(),
                    new Dot(), new If(), 
                    new Equal(), new NotEqual(), new LT(), new GT(), new LE(), new GE()
                };

                internal static readonly Shader texOpShader;
                private static readonly Dictionary<int, Color> chanSelectors = new Dictionary<int, Color> {
                    { 0, new Color(1, 0, 0, 0) },
                    { 1, new Color(0, 1, 0, 0) },
                    { 2, new Color(0, 0, 1, 0) },
                    { 3, Color.black }
                };

                private readonly IMethodFunc func = null;
                private readonly Func<List<Node>, Material, object> evalFunc = null;

                static Method() {
                    texOpShader = ShaderAB.LoadAsset<Shader>("vsharper_texture_operations.shader");
                    if (texOpShader == null) {
                        Log.Message("[VSharper] Could not load texture operation shader! Texture migration functions will not work.");
                    }
                }

                public Method(MigrationFormula f, string rawText) {
                    Formula = f;
                    Type = NodeType.Method;
                    Raw = rawText.Trim();

                    string funcName = "";
                    string funcSub = "";
                    Children = new List<Node>();
                    string rem = Raw.Substring(1, Raw.Length - 2); // Removes parentheses
                    while(true) {
                        // Log.Debug("Remaining text: " + rem);
                        string match = ParseNextNode(rem);
                        if (match != null) {
                            string res = match.Trim();
                            if (func == null) {
                                string[] resSplit = res.Split('.');
                                string resRoot = resSplit[0];
                                if (resSplit.Length > 1)
                                    funcSub = resSplit[1];
                                foreach (var fun in funcs)
                                    if (Regex.IsMatch(resRoot, fun.NamePattern, regOpt)) {
                                        funcName = resRoot;
                                        func = fun;
                                        break;
                                    }
                                if (func == null)
                                    throw new ArgumentException($"Unknown function \"{res}\" in \"{Raw}\"!");
                            } else {
                                Children.Add(MakeNode(f, res));
                            }
                            rem = rem.Substring(match.Length).Trim();
                            if (rem.Length == 0)
                                break;
                        } else {
                            throw new ArgumentException($"Couldn't parse next in \"{rem}\" from \"{Raw}\"!");
                        }
                    }

                    var invalid = new ArgumentException($"Inputs for method \"{funcName}\" were invalid in \"{Raw}\": "
                            + string.Join(", ", Children.Select(n => n.ValueType.ToString()).ToArray()));
                    NodeValueType valueType;
                    if (funcSub != "" && func is ISubMethodFunc subFunc) {
                        if (!subFunc.Validate(funcSub, Children, out evalFunc, out valueType))
                            throw invalid;
                    } else {
                        if (!func.Validate(Children, out evalFunc, out valueType))
                            throw invalid;
                    }
                    ValueType = valueType;
                }

                public override object Evaluate(Material source) {
                    if (Formula.evalCache.TryGetValue(this, out object val))
                        return val;
                    
                    object res;
                    if (func.IsNullSensitive && Children.Any(x => x.Evaluate(source) == null)) {
                        res = null;
                    } else {
                        res = evalFunc.Invoke(Children, source);
                    }
                    
                    Formula.evalCache[this] = res;
                    return res;
                }

                public static Texture2D TexSwizzle(object r, object g, object b, object a, Color? outCol = null) {
                    if (texOpShader == null)
                        return Texture2D.blackTexture;

                    object[] channels = new object[4] { r, g, b, a };

                    TextureWrapMode? wrapMode = null;
                    int? anisoLevel = null;
                    FilterMode? filterMode = null;

                    Texture[] texes = new Texture[4];
                    Color?[] inCols = new Color?[4];
                    for (int i = 0; i < 4; i++) {
                        object chan = channels[i];
                        if (chan is float floatval) {
                            texes[i] = Create(1).BackgroundColor(new Color(floatval, floatval, floatval, floatval)).ToTexture2D();
                        } else if (chan is int intval) {
                            texes[i] = Create(1).BackgroundColor(new Color(intval, intval, intval, intval)).ToTexture2D();
                        } else if (chan is Color col) {
                            texes[i] = Create(1).BackgroundColor(col).ToTexture2D();
                        } else if (chan is Vector4 vec) {
                            texes[i] = Create(1).BackgroundColor((Color)vec).ToTexture2D();
                        } else if (chan is Texture2D tex) {
                            texes[i] = tex.GetReadable();
                            if (!wrapMode.HasValue) wrapMode = tex.wrapMode;
                            if (!anisoLevel.HasValue) anisoLevel = tex.anisoLevel;
                            if (!filterMode.HasValue) filterMode = tex.filterMode;
                        } else if (chan is TexChannel texChan) {
                            texes[i] = texChan.tex.GetReadable();
                            inCols[i] = chanSelectors[texChan.ch];
                            if (!wrapMode.HasValue) wrapMode = texChan.tex.wrapMode;
                            if (!anisoLevel.HasValue) anisoLevel = texChan.tex.anisoLevel;
                            if (!filterMode.HasValue) filterMode = texChan.tex.filterMode;
                        } else if (chan is RenderTexture rtChan) {
                            texes[i] = rtChan.GetReadable();
                            if (!wrapMode.HasValue) wrapMode = rtChan.wrapMode;
                            if (!anisoLevel.HasValue) anisoLevel = rtChan.anisoLevel;
                            if (!filterMode.HasValue) filterMode = rtChan.filterMode;
                        } else {
                            throw new ArgumentException($"Argument type {chan.GetType()} not supported for parameter {i} in TexSwizzle!");
                        }
                    }

                    Material mat = new Material(texOpShader);
                    for (int i = 0; i < 4; i++) {
                        int idx = i + 1;
                        mat.SetTexture("_T" + idx, texes[i]);
                        if (inCols[i].HasValue)
                            mat.SetColor("_InC" + idx, inCols[i].Value);
                    }
                    if (outCol.HasValue)
                        mat.SetColor("_OutCol", outCol.Value);

                    Vector2 dims = texes.Select(t => {
                        if (t is Texture2D t2d) return new Vector2(t2d.width, t2d.height);
                        else if (t is RenderTexture tR) return new Vector2(tR.width, tR.height);
                        else if (t is Cubemap tCube) return new Vector2(tCube.width, tCube.height);
                        throw new NotImplementedException(t.GetType().ToString());
                    }).Aggregate((x, y) => new Vector2(Mathf.Max(x.x, y.x), Mathf.Max(x.y, y.y)));

                    RenderTexture rt = RenderTexture.GetTemporary(Mathf.RoundToInt(dims.x), Mathf.RoundToInt(dims.y), 0);
                    rt.anisoLevel = anisoLevel ?? 0;
                    rt.filterMode = filterMode ?? FilterMode.Trilinear;
                    rt.wrapMode = wrapMode ?? TextureWrapMode.Repeat;

                    bool sRGB = GL.sRGBWrite;
                    try {
                        GL.sRGBWrite = true;
                        Graphics.Blit(texes[0], rt, mat, 0);
                        return rt.To2D();
                    } finally {
                        GL.sRGBWrite = sRGB;
                        RenderTexture.ReleaseTemporary(rt);
                    }
                }

                public static Texture2D TexMath(Texture orig, object add = null, object mult = null, bool sub = false) {
                    if (texOpShader == null)
                        return Texture2D.blackTexture;
                    
                    add ??= Color.clear;
                    mult ??= Color.white;

                    Texture2D orig2D;
                    if (orig == null) throw new ArgumentException("Original cannot be null!");
                    switch (orig) {
                        case RenderTexture origRT:
                        case Texture2D origt2D:
                            orig2D = orig.GetReadable();
                            break;
                        default:
                            throw new ArgumentException("Original can only be RenderTexture or Texture2D!");
                    }
                    List<Texture> texes = new List<Texture> { orig };

                    TextureWrapMode wrapMode = orig.wrapMode;
                    int anisoLevel = orig.anisoLevel;
                    FilterMode filterMode = orig.filterMode;

                    Material mat = new Material(texOpShader);
                    mat.SetTexture("_T1", From(orig2D).ToTexture2D());
                    mat.SetColor("_InC1", Color.white);
                    if (sub) mat.EnableKeyword("_SUB");

                    if (add is Color addC) {
                        mat.SetColor("_OutCol", addC.gamma);
                        mat.SetTexture("_T3", Create(1).BackgroundColor(Color.clear).ToTexture2D());
                    } else if (add is float addF) {
                        mat.SetColor("_OutCol", new Color(addF, addF, addF, addF).gamma);
                        mat.SetTexture("_T3", Create(1).BackgroundColor(Color.clear).ToTexture2D());
                    } else if (add is Texture2D addT) {
                        mat.SetColor("_OutCol", Color.clear);
                        mat.SetTexture("_T3", From(addT).ToTexture2D());
                        texes.Add(addT);
                        wrapMode = addT.wrapMode;
                        anisoLevel = addT.anisoLevel;
                        filterMode = addT.filterMode;
                    } else if (add is TexChannel addChan) {
                        mat.SetColor("_OutCol", Color.clear);
                        mat.SetTexture("_T3", TexSwizzle(addChan, addChan, addChan, addChan));
                        texes.Add(addChan.tex);
                        wrapMode = addChan.tex.wrapMode;
                        anisoLevel = addChan.tex.anisoLevel;
                        filterMode = addChan.tex.filterMode;
                    } else {
                        throw new ArgumentException("Can only add Float, Color, Texture2D, or TexChannel!");
                    }

                    if (mult is Color multC) {
                        mat.SetColor("_InC1", multC.gamma);
                        mat.SetTexture("_T2", Create(1).BackgroundColor(Color.white).ToTexture2D());
                    } else if (mult is float multF) {
                        mat.SetColor("_InC1", new Color(multF, multF, multF, multF).gamma);
                        mat.SetTexture("_T2", Create(1).BackgroundColor(Color.white).ToTexture2D());
                    } else if (mult is Texture2D multT) {
                        mat.SetColor("_InC1", Color.white);
                        mat.SetTexture("_T2", From(multT).ToTexture2D());
                        texes.Add(multT);
                        wrapMode = multT.wrapMode;
                        anisoLevel = multT.anisoLevel;
                        filterMode = multT.filterMode;
                    } else if (mult is TexChannel multChan) {
                        mat.SetColor("_InC1", Color.white);
                        mat.SetTexture("_T2", TexSwizzle(multChan, multChan, multChan, multChan));
                        texes.Add(multChan.tex);
                        wrapMode = multChan.tex.wrapMode;
                        anisoLevel = multChan.tex.anisoLevel;
                        filterMode = multChan.tex.filterMode;
                    } else {
                        throw new ArgumentException("Can only multiply by Float, Color, Texture2D, or TexChannel!");
                    }
                    
                    Vector2 dims = texes.Select(t => {
                        if (t is Texture2D t2d) return new Vector2(t2d.width, t2d.height);
                        else if (t is RenderTexture tR) return new Vector2(tR.width, tR.height);
                        else if (t is Cubemap tCube) return new Vector2(tCube.width, tCube.height);
                        throw new NotImplementedException(t.GetType().ToString());
                    }).Aggregate((x, y) => new Vector2(Mathf.Max(x.x, y.x), Mathf.Max(x.y, y.y)));

                    RenderTexture rt = RenderTexture.GetTemporary(Mathf.RoundToInt(dims.x), Mathf.RoundToInt(dims.y), 1);
                    rt.wrapMode = wrapMode;
                    rt.anisoLevel = anisoLevel;
                    rt.filterMode = filterMode;

                    bool sRGB = GL.sRGBWrite;
                    try {
                        GL.sRGBWrite = false;
                        Graphics.Blit(texes[0], rt, mat, 1);
                        return rt.To2D();
                    } finally {
                        GL.sRGBWrite = sRGB;
                        RenderTexture.ReleaseTemporary(rt);
                    }
                }

                private interface IMethodFunc {
                    bool IsNullSensitive { get; }
                    string NamePattern { get; }
                    bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType);
                }

                private interface ISubMethodFunc {
                    bool Validate(string sub, List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType);
                }

                private class Add : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(\+|add)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;
                        
                        if (inputs.Count < 2)
                            return false;

                        if (inputs.All(x => x.ValueType == NodeValueType.Boolean)) {
                            eval = (x, y) => x.Select(x => (bool)x.Evaluate(y)).Aggregate((acc, item) => acc || item);
                            valueType = NodeValueType.Boolean;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => x.Select(x => (float)x.Evaluate(y)).Aggregate((acc, item) => acc + item);
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Color)) {
                            eval = (x, y) => x.Select(x => (Color)x.Evaluate(y)).Aggregate((acc, item) => acc + item);
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Vector)) {
                            eval = (x, y) => x.Select(x => (Vector4)x.Evaluate(y)).Aggregate((acc, item) => acc + item);
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2 && inputs.All(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                return TexMath((Texture)x[0].Evaluate(y), x[1].Evaluate(y));
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2 
                                && inputs.Any(x => x.ValueType == NodeValueType.Color)
                                && inputs.Any(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                Texture tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                object add = (x[0].ValueType == NodeValueType.Color ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, add);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(n => n.ValueType == NodeValueType.Texture)
                                && inputs.Any(n => n.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                Texture tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                object add = (x[0].ValueType == NodeValueType.Float ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, add: add);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(n => n.ValueType == NodeValueType.Texture)
                                && inputs.Any(n => n.ValueType == NodeValueType.TexChannel)) {
                            eval = (x, y) => {
                                Texture tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                object add = (x[0].ValueType == NodeValueType.TexChannel ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, add: add);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(n => n.ValueType == NodeValueType.Float)
                                && inputs.Any(n => n.ValueType == NodeValueType.TexChannel)) {
                            eval = (x, y) => {
                                TexChannel chan = (TexChannel)(x[0].ValueType == NodeValueType.TexChannel ? x[0] : x[1]).Evaluate(y);
                                object add = (x[0].ValueType == NodeValueType.Float ? x[0] : x[1]).Evaluate(y);
                                return new TexChannel(TexMath(chan.tex, add: add), chan.ch);
                            };
                            valueType = NodeValueType.TexChannel;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(n => n.ValueType == NodeValueType.Color)
                                && inputs.Any(n => n.ValueType == NodeValueType.TexChannel)) {
                            eval = (x, y) => {
                                TexChannel chan = (TexChannel)(x[0].ValueType == NodeValueType.TexChannel ? x[0] : x[1]).Evaluate(y);
                                object add = (x[0].ValueType == NodeValueType.Color ? x[0] : x[1]).Evaluate(y);
                                Texture2D tex = TexSwizzle(chan, chan, chan, chan);
                                return TexMath(tex, add: add);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }

                        return false;
                    }
                }

                private class Subtract : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(-|sub|subtract)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 1:
                                NodeValueType t = inputs[0].ValueType;
                                if (t == NodeValueType.Float) {
                                    eval = (x, y) => -(float)x[0].Evaluate(y);
                                    valueType = t;
                                    return true;
                                }
                                if (t == NodeValueType.Color) {
                                    eval = (x, y) => Color.clear - (Color)x[0].Evaluate(y);
                                    valueType = t;
                                    return true;
                                }
                                if (t == NodeValueType.Vector) {
                                    eval = (x, y) => -(Vector4)x[0].Evaluate(y);
                                    valueType = t;
                                    return true;
                                }
                                break;
                            default:
                                if (inputs.All(x => x.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => x.Select(x => (float)x.Evaluate(y)).Aggregate((acc, item) => acc - item);
                                    valueType = NodeValueType.Float;
                                    return true;
                                }
                                if (inputs.All(x => x.ValueType == NodeValueType.Color)) {
                                    eval = (x, y) => x.Select(x => (Color)x.Evaluate(y)).Aggregate((acc, item) => acc - item);
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (inputs.All(x => x.ValueType == NodeValueType.Vector)) {
                                    eval = (x, y) => x.Select(x => (Vector4)x.Evaluate(y)).Aggregate((acc, item) => acc - item);
                                    valueType = NodeValueType.Vector;
                                    return true;
                                }
                                if (inputs.Count == 2 && inputs.All(x => x.ValueType == NodeValueType.Texture)) {
                                    eval = (x, y) => {
                                        Texture tex1 = (Texture)x[0].Evaluate(y);
                                        Texture tex2 = (Texture)x[1].Evaluate(y);
                                        return TexMath(tex1, add: tex2, sub: true);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (inputs.Count == 2 
                                        && inputs.Any(n => n.ValueType == NodeValueType.Texture)
                                        && inputs.Any(n => n.ValueType == NodeValueType.Color)) {
                                    eval = (x, y) => {
                                        if (x[0].ValueType == NodeValueType.Texture) {
                                            Texture tex = (Texture)x[0].Evaluate(y);
                                            Color col = (Color)x[1].Evaluate(y);
                                            return TexMath(tex, add: col, sub: true);
                                        } else {
                                            Color col = (Color)x[0].Evaluate(y);
                                            Texture tex = (Texture)x[1].Evaluate(y);
                                            return TexMath(Create(1).BackgroundColor(col).ToTexture2D(), add: tex, sub: true);
                                        }
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (inputs.Count == 2 
                                        && inputs.Any(n => n.ValueType == NodeValueType.Texture)
                                        && inputs.Any(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (x[0].ValueType == NodeValueType.Texture) {
                                            Texture tex = (Texture)x[0].Evaluate(y);
                                            float num = (float)x[1].Evaluate(y);
                                            return TexMath(tex, add: num, sub: true);
                                        } else {
                                            float num = (float)x[0].Evaluate(y);
                                            Texture tex = (Texture)x[1].Evaluate(y);
                                            return TexMath(TexSwizzle(num, num, num, num), add: tex, sub: true);
                                        }
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (inputs.Count == 2
                                        && inputs.Any(n => n.ValueType == NodeValueType.Texture)
                                        && inputs.Any(n => n.ValueType == NodeValueType.TexChannel)) {
                                    eval = (x, y) => {
                                        if (x[0].ValueType == NodeValueType.Texture) {
                                            Texture tex = (Texture)x[0].Evaluate(y);
                                            TexChannel chan = (TexChannel)x[1].Evaluate(y);
                                            return TexMath(tex, add: chan, sub: true);
                                        } else {
                                            TexChannel chan = (TexChannel)x[0].Evaluate(y);
                                            Texture tex = (Texture)x[1].Evaluate(y);
                                            return TexMath(TexSwizzle(chan, chan, chan, chan), add: tex, sub: true);
                                        }
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (inputs.Count == 2
                                        && inputs.Any(n => n.ValueType == NodeValueType.Float)
                                        && inputs.Any(n => n.ValueType == NodeValueType.TexChannel)) {
                                    eval = (x, y) => {
                                        if (x[0].ValueType == NodeValueType.Float) {
                                            float f = (float)x[0].Evaluate(y);
                                            var tex = Create(1).BackgroundColor(new Color(f, f, f, f)).ToTexture2D();
                                            TexChannel chan = (TexChannel)x[1].Evaluate(y);
                                            return new TexChannel(TexMath(tex, add: chan, sub: true), chan.ch);
                                        } else {
                                            float f = (float)x[1].Evaluate(y);
                                            TexChannel chan = (TexChannel)x[0].Evaluate(y);
                                            return new TexChannel(TexMath(chan.tex, add: f, sub: true), chan.ch);
                                        }
                                    };
                                    valueType = NodeValueType.TexChannel;
                                    return true;
                                }
                                if (inputs.Count == 2
                                        && inputs.Any(n => n.ValueType == NodeValueType.Color)
                                        && inputs.Any(n => n.ValueType == NodeValueType.TexChannel)) {
                                    eval = (x, y) => {
                                        if (x[0].ValueType == NodeValueType.Color) {
                                            Color c = (Color)x[0].Evaluate(y);
                                            var tex = Create(1).BackgroundColor(c).ToTexture2D();
                                            TexChannel chan = (TexChannel)x[1].Evaluate(y);
                                            return TexMath(tex, add: chan, sub: true);
                                        } else {
                                            Color c = (Color)x[1].Evaluate(y);
                                            TexChannel chan = (TexChannel)x[0].Evaluate(y);
                                            Texture2D tex = TexSwizzle(chan, chan, chan, chan);
                                            return TexMath(tex, add: c, sub: true);
                                        }
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                break;
                        }

                        return false;
                    }
                }

                private class Multiply : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(\*|×|x|mul|mult|multiply)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count < 2)
                            return false;

                        if (inputs.All(x => x.ValueType == NodeValueType.Boolean)) {
                            eval = (x, y) => x.Select(x => (bool)x.Evaluate(y)).Aggregate((acc, item) => acc && item);
                            valueType = NodeValueType.Boolean;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => x.Select(x => (float)x.Evaluate(y)).Aggregate((acc, item) => acc * item);
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Color)) {
                            eval = (x, y) => x.Select(x => (Color)x.Evaluate(y)).Aggregate((acc, item) => acc * item);
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Vector)) {
                            eval = (x, y) => x.Select(x => (Vector4)x.Evaluate(y)).Aggregate((acc, item) => 
                                new Vector4(acc.x * item.x, acc.y * item.y, acc.z * item.z, acc.w * item.w));
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2 && inputs.All(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                return TexMath((Texture)x[0].Evaluate(y), mult: x[1].Evaluate(y));
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2 && inputs.All(x => x.ValueType == NodeValueType.TexChannel)) {
                            eval = (x, y) => {
                                var c1 = (TexChannel)x[0].Evaluate(y);
                                var c2 = (TexChannel)x[1].Evaluate(y);
                                var t1 = TexSwizzle(c1, 0, 0, 0);
                                var t2 = TexSwizzle(c2, 0, 0, 0);
                                return new TexChannel(TexMath(t1, mult: t2), 0);
                            };
                            valueType = NodeValueType.TexChannel;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs.Any(x => x.ValueType == NodeValueType.Color)
                            && inputs.Any(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                if (x[0].ValueType == NodeValueType.Float)
                                    return ((float)x[0].Evaluate(y)) * ((Color)x[1].Evaluate(y));
                                return ((float)x[1].Evaluate(y)) * ((Color)x[0].Evaluate(y));
                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs.Any(x => x.ValueType == NodeValueType.Vector)
                            && inputs.Any(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                if (x[0].ValueType == NodeValueType.Float)
                                    return ((float)x[0].Evaluate(y)) * ((Vector4)x[1].Evaluate(y));
                                return ((float)x[1].Evaluate(y)) * ((Vector4)x[0].Evaluate(y));
                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(x => x.ValueType == NodeValueType.Float)
                                && inputs.Any(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                var tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                var f = (float)(x[0].ValueType == NodeValueType.Float ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, mult: f);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(x => x.ValueType == NodeValueType.Color)
                                && inputs.Any(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                var tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                var col = (Color)(x[0].ValueType == NodeValueType.Color ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, mult: col);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(x => x.ValueType == NodeValueType.Vector)
                                && inputs.Any(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                var tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                var vec = (Vector4)(x[0].ValueType == NodeValueType.Vector ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, mult: (Color)vec);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(x => x.ValueType == NodeValueType.TexChannel)
                                && inputs.Any(x => x.ValueType == NodeValueType.Texture)) {
                            eval = (x, y) => {
                                var tex = (Texture)(x[0].ValueType == NodeValueType.Texture ? x[0] : x[1]).Evaluate(y);
                                var chan = (TexChannel)(x[0].ValueType == NodeValueType.TexChannel ? x[0] : x[1]).Evaluate(y);
                                return TexMath(tex, mult: TexSwizzle(chan, chan, chan, chan));
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(x => x.ValueType == NodeValueType.TexChannel)
                                && inputs.Any(x => x.ValueType == NodeValueType.Color)) {
                            eval = (x, y) => {
                                var col = (Color)(x[0].ValueType == NodeValueType.Color ? x[0] : x[1]).Evaluate(y);
                                var chan = (TexChannel)(x[0].ValueType == NodeValueType.TexChannel ? x[0] : x[1]).Evaluate(y);
                                return TexMath(TexSwizzle(chan, chan, chan, chan), mult: col);
                            };
                            valueType = NodeValueType.Texture;
                            return true;
                        }
                        if (inputs.Count == 2
                                && inputs.Any(x => x.ValueType == NodeValueType.Float)
                                && inputs.Any(x => x.ValueType == NodeValueType.TexChannel)) {
                            eval = (x, y) => {
                                var num = (float)(x[0].ValueType == NodeValueType.Float ? x[0] : x[1]).Evaluate(y);
                                var chan = (TexChannel)(x[0].ValueType == NodeValueType.TexChannel ? x[0] : x[1]).Evaluate(y);
                                return new TexChannel(TexMath(TexSwizzle(chan, 0, 0, 0), mult: num), 0);
                            };
                            valueType = NodeValueType.TexChannel;
                            return true;
                        }

                        return false;
                    }
                }

                private class Divide : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(/|div|divide)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count < 2)
                            return false;

                        if (inputs.All(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => x.Select(x => (float)x.Evaluate(y)).Aggregate((acc, item) => acc / item);
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Vector)) {
                            eval = (x, y) => x.Select(x => (Vector4)x.Evaluate(y)).Aggregate((acc, item) =>
                                new Vector4(acc.x / item.x, acc.y / item.y, acc.z / item.z, acc.w / item.w));
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs[0].ValueType == NodeValueType.Color
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => ((Color)x[0].Evaluate(y)) / ((float)x[1].Evaluate(y));
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs[0].ValueType == NodeValueType.Vector
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => ((Vector4)x[0].Evaluate(y)) / ((float)x[1].Evaluate(y));
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs[0].ValueType == NodeValueType.Texture
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => 
                                TexMath((Texture)x[0].Evaluate(y), mult: 1 / Mathf.Max((float)x[1].Evaluate(y), 1E-05f));
                            valueType = NodeValueType.Texture;
                            return true;
                        }

                        return false;
                    }
                }

                private class And : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(&+|and)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 0)
                            return false;

                        eval = (x, y) => {
                            return x.All(n => {
                                object val = n.Evaluate(y);
                                return n.ValueType switch {
                                    NodeValueType.Float => val != null && Mathf.Abs((float)val) > 1E-05f,
                                    NodeValueType.Boolean => val != null && (bool)val,
                                    _ => val != null
                                };
                            });
                        };
                        valueType = NodeValueType.Boolean;
                        return true;
                    }
                }

                private class Or : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(\|+|or)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 0)
                            return false;

                        eval = (x, y) => {
                            return x.Any(n => {
                                object val = n.Evaluate(y);
                                return n.ValueType switch {
                                    NodeValueType.Float => val != null && Mathf.Abs((float)val) > 1E-05f,
                                    NodeValueType.Boolean => val != null && (bool)val,
                                    _ => val != null
                                };
                            });
                        };
                        valueType = NodeValueType.Boolean;
                        return true;
                    }
                }

                private class Not : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(!|not)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 1)
                            return false;

                        eval = (x, y) => {
                            object val = x[0].Evaluate(y);
                            return x[0].ValueType switch {
                                NodeValueType.Float => val == null || Mathf.Abs((float)val) <= 1E-05f,
                                NodeValueType.Boolean => val == null || !(bool)x[0].Evaluate(y),
                                _ => val == null
                            };
                        };
                        valueType = NodeValueType.Boolean;
                        return true;
                    }
                }

                private class Min : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(min|minimum)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count < 2)
                            return false;

                        if (inputs.All(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => x.Select(x => (float)x.Evaluate(y)).Aggregate((acc, item) => Mathf.Min(acc, item));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Color)) {
                            eval = (x, y) => x.Select(x => (Color)x.Evaluate(y)).Aggregate((a, b) =>
                                new Color(Mathf.Min(a.r, b.r), Mathf.Min(a.g, b.g), Mathf.Min(a.b, b.b), Mathf.Min(a.a, b.a))
                            );
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Vector)) {
                            eval = (x, y) => x.Select(x => (Vector4)x.Evaluate(y)).Aggregate((a, b) =>
                                new Vector4(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Min(a.z, b.z), Mathf.Min(a.w, b.w))
                            );
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs.Any(x => x.ValueType == NodeValueType.Vector)
                            && inputs.Any(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                float f;
                                Vector4 v;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    v = (Vector4)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    v = (Vector4)x[0].Evaluate(y);
                                }
                                return new Vector4(Mathf.Min(f, v.x), Mathf.Min(f, v.y), Mathf.Min(f, v.z), Mathf.Min(f, v.w));
                                
                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs.Any(x => x.ValueType == NodeValueType.Color)
                            && inputs.Any(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                float f;
                                Color c;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    c = (Color)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    c = (Color)x[0].Evaluate(y);
                                }
                                return new Color(Mathf.Min(f, c.r), Mathf.Min(f, c.g), Mathf.Min(f, c.b), Mathf.Min(f, c.a));

                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Max : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(max|maximum)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count < 2)
                            return false;

                        if (inputs.All(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => x.Select(x => (float)x.Evaluate(y)).Aggregate((acc, item) => Mathf.Max(acc, item));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Color)) {
                            eval = (x, y) => x.Select(x => (Color)x.Evaluate(y)).Aggregate((a, b) =>
                                new Color(Mathf.Max(a.r, b.r), Mathf.Max(a.g, b.g), Mathf.Max(a.b, b.b), Mathf.Max(a.a, b.a))
                            );
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (inputs.All(x => x.ValueType == NodeValueType.Vector)) {
                            eval = (x, y) => x.Select(x => (Vector4)x.Evaluate(y)).Aggregate((a, b) =>
                                new Vector4(Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y), Mathf.Max(a.z, b.z), Mathf.Max(a.w, b.w))
                            );
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs.Any(x => x.ValueType == NodeValueType.Vector)
                            && inputs.Any(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                float f;
                                Vector4 v;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    v = (Vector4)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    v = (Vector4)x[0].Evaluate(y);
                                }
                                return new Vector4(Mathf.Max(f, v.x), Mathf.Max(f, v.y), Mathf.Max(f, v.z), Mathf.Max(f, v.w));

                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs.Count == 2
                            && inputs.Any(x => x.ValueType == NodeValueType.Color)
                            && inputs.Any(x => x.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                float f;
                                Color c;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    c = (Color)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    c = (Color)x[0].Evaluate(y);
                                }
                                return new Color(Mathf.Max(f, c.r), Mathf.Max(f, c.g), Mathf.Max(f, c.b), Mathf.Max(f, c.a));

                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Clamp : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^clamp$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 3)
                            return false;

                        NodeValueType[] types = inputs.Select(n => n.ValueType).ToArray();

                        if (types.All(t => t == NodeValueType.Float)) {
                            eval = (x, y) => {
                                float[] args = x.Select(x => (float)x.Evaluate(y)).ToArray();
                                return Mathf.Clamp(args[0], args[1], args[2]);
                            };
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (types.All(t => t == NodeValueType.Color)) {
                            eval = (x, y) => {
                                float[][] vs = x.Select(x => ((Color)x.Evaluate(y)).ToArray()).ToArray();
                                return new Color(Clamp(0), Clamp(1), Clamp(2), Clamp(3));

                                float Clamp(int idx) {
                                    return Mathf.Clamp(vs[0][idx], vs[1][idx], vs[2][idx]);
                                }
                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (types.All(t => t == NodeValueType.Vector)) {
                            eval = (x, y) => {
                                float[][] vs = x.Select(x => ((Vector4)x.Evaluate(y)).ToArray()).ToArray();
                                return new Vector4(Clamp(0), Clamp(1), Clamp(2), Clamp(3));

                                float Clamp(int idx) {
                                    return Mathf.Clamp(vs[0][idx], vs[1][idx], vs[2][idx]);
                                }
                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (types[0] == NodeValueType.Color
                                && types[1] == NodeValueType.Float
                                && types[2] == NodeValueType.Float) {
                            eval = (x, y) => {
                                float[] v = ((Color)x[0].Evaluate(y)).ToArray();
                                float min = (float)x[1].Evaluate(y);
                                float max = (float)x[2].Evaluate(y);
                                return new Color(Clamp(0), Clamp(1), Clamp(2), Clamp(3));
                                
                                float Clamp(int idx) {
                                    return Mathf.Clamp(v[idx], min, max);
                                }
                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }
                        if (types[0] == NodeValueType.Vector
                                && types[1] == NodeValueType.Float
                                && types[2] == NodeValueType.Float) {
                            eval = (x, y) => {
                                float[] v = ((Vector4)x[0].Evaluate(y)).ToArray();
                                float min = (float)x[1].Evaluate(y);
                                float max = (float)x[2].Evaluate(y);
                                return new Vector4(Clamp(0), Clamp(1), Clamp(2), Clamp(3));

                                float Clamp(int idx) {
                                    return Mathf.Clamp(v[idx], min, max);
                                }
                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Floor : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(fl|floor)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 1)
                            return false;

                        if (inputs[0].ValueType == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Floor((float)x[0].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }

                        return false;
                    }
                }

                private class Ceiling : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(cl|ceil|ceiling)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 1)
                            return false;

                        if (inputs[0].ValueType == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Ceil((float)x[0].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }

                        return false;
                    }
                }

                private class Round : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^round$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 1 && inputs[0].ValueType == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Round((float)x[0].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.Count == 2 && inputs.All(n => n.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                int digits = Mathf.RoundToInt((float)x[1].Evaluate(y));
                                return (float)Math.Round((double)(float)x[0].Evaluate(y), digits);
                            };
                            valueType = NodeValueType.Float;
                            return true;
                        }

                        return false;
                    }
                }

                private class Power : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(\^|pow|power)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 1 && inputs[0].ValueType == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Pow(2.718281828f, (float)x[0].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.Count != 2)
                            return false;

                        if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => Mathf.Pow((float)x[0].Evaluate(y), (float)x[1].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs[0].ValueType == NodeValueType.Vector
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => {
                                float f;
                                Vector4 v;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    v = (Vector4)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    v = (Vector4)x[0].Evaluate(y);
                                }
                                return new Vector4(Mathf.Pow(v.x, f), Mathf.Pow(v.y, f), Mathf.Pow(v.z, f), Mathf.Pow(v.w, f));

                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs[0].ValueType == NodeValueType.Color
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => {
                                float f;
                                Color c;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    c = (Color)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    c = (Color)x[0].Evaluate(y);
                                }
                                return new Color(Mathf.Pow(c.r, f), Mathf.Pow(c.g, f), Mathf.Pow(c.b, f), Mathf.Pow(c.a, f));

                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Logarithm : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(log|logarithm)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 1 && inputs[0].ValueType == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Log((float)x[0].Evaluate(y), 2.718281828f);
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs.Count != 2)
                            return false;

                        if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => Mathf.Log((float)x[0].Evaluate(y), (float)x[1].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs[0].ValueType == NodeValueType.Vector
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => {
                                float f;
                                Vector4 v;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    v = (Vector4)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    v = (Vector4)x[0].Evaluate(y);
                                }
                                return new Vector4(Mathf.Log(v.x, f), Mathf.Log(v.y, f), Mathf.Log(v.z, f), Mathf.Log(v.w, f));

                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs[0].ValueType == NodeValueType.Color
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => {
                                float f;
                                Color c;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    f = (float)x[0].Evaluate(y);
                                    c = (Color)x[1].Evaluate(y);
                                } else {
                                    f = (float)x[1].Evaluate(y);
                                    c = (Color)x[0].Evaluate(y);
                                }
                                return new Color(Mathf.Log(c.r, f), Mathf.Log(c.g, f), Mathf.Log(c.b, f), Mathf.Log(c.a, f));

                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Root : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(r|root|sqrt)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 1 && inputs[0].ValueType == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Sqrt((float)x[0].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }

                        if (inputs.Count != 2)
                            return false;

                        if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => Mathf.Pow((float)x[0].Evaluate(y), 1 / (float)x[1].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (inputs[0].ValueType == NodeValueType.Vector
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => {
                                float r;
                                Vector4 v;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    r = 1 / (float)x[0].Evaluate(y);
                                    v = (Vector4)x[1].Evaluate(y);
                                } else {
                                    r = 1 / (float)x[1].Evaluate(y);
                                    v = (Vector4)x[0].Evaluate(y);
                                }
                                return new Vector4(Mathf.Pow(v.x, r), Mathf.Pow(v.y, r), Mathf.Pow(v.z, r), Mathf.Pow(v.w, r));

                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (inputs[0].ValueType == NodeValueType.Color
                            && inputs[1].ValueType == NodeValueType.Float) {
                            eval = (x, y) => {
                                float r;
                                Color c;
                                if (x[0].ValueType == NodeValueType.Float) {
                                    r = 1 / (float)x[0].Evaluate(y);
                                    c = (Color)x[1].Evaluate(y);
                                } else {
                                    r = 1 / (float)x[1].Evaluate(y);
                                    c = (Color)x[0].Evaluate(y);
                                }
                                return new Color(Mathf.Pow(c.r, r), Mathf.Pow(c.g, r), Mathf.Pow(c.b, r), Mathf.Pow(c.a, r));

                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Abs : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(abs|absolute)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 1)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        if (t == NodeValueType.Float) {
                            eval = (x, y) => Mathf.Abs((float)x[0].Evaluate(y));
                            valueType = NodeValueType.Float;
                            return true;
                        }
                        if (t == NodeValueType.Vector) {
                            eval = (x, y) => {
                                Vector4 v = (Vector4)x[0].Evaluate(y);
                                return new Vector4(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z), Mathf.Abs(v.w));
                            };
                            valueType = NodeValueType.Vector;
                            return true;
                        }
                        if (t == NodeValueType.Color) {
                            eval = (x, y) => {
                                Color c = (Color)x[0].Evaluate(y);
                                return new Color(Mathf.Abs(c.r), Mathf.Abs(c.g), Mathf.Abs(c.b), Mathf.Abs(c.a));
                            };
                            valueType = NodeValueType.Color;
                            return true;
                        }

                        return false;
                    }
                }

                private class Modulo : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(mod|modulo|rem|remainder|%)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 2)
                            return false;
                        if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                            eval = (x, y) => {
                                float a = (float)x[0].Evaluate(y);
                                float b = (float)x[1].Evaluate(y);
                                return a - Mathf.Floor(a / b) * b;
                            };
                            valueType = NodeValueType.Float;
                            return true;
                        }

                        return false;
                    }
                }
                
                private class Num : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(f|float|n|num|number)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 1:
                                Node n = inputs[0];
                                if (n.Type == NodeType.Property) {
                                    eval = (x, y) => {
                                        Property p = (Property)x[0];
                                        return p.Evaluate(y, FormulaType.Float);
                                    };
                                    valueType = NodeValueType.Float;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Float) {
                                    eval = (x, y) => x[0].Evaluate(y);
                                    valueType = NodeValueType.Float;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Boolean) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        bool v = (bool)x[0].Evaluate(y);
                                        return v ? 1f : 0f;
                                    };
                                    valueType = NodeValueType.Float;
                                    return true;
                                }
                                break;
                        }

                        return false;
                    }
                
                    private static bool DefaultNullCheck(List<Node> x, Material y) {
                        foreach (var n in x)
                            if (n.Evaluate(y) == null)
                                return false;
                        return true;
                    }
                }

                private class Col : IMethodFunc, ISubMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(c|col|color)$"; }
                    
                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 1:
                                Node n = inputs[0];
                                if (n.Type == NodeType.Property) {
                                    eval = (x, y) => {
                                        Property p = (Property)x[0];
                                        return p.Evaluate(y, FormulaType.Color);
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Float) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float f = (float)x[0].Evaluate(y);
                                        return new Color(f, f, f, 1);
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Vector) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        return (Color)(Vector4)x[0].Evaluate(y);
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Color) {
                                    eval = (x, y) => x[0].Evaluate(y);
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                            case 2:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float f = (float)x[0].Evaluate(y);
                                        float a = (float)x[1].Evaluate(y);
                                        return new Color(f, f, f, a);
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                            case 3:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float r = (float)x[0].Evaluate(y);
                                        float g = (float)x[1].Evaluate(y);
                                        float b = (float)x[2].Evaluate(y);
                                        return new Color(r, g, b, 1);
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                            case 4:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float r = (float)x[0].Evaluate(y);
                                        float g = (float)x[1].Evaluate(y);
                                        float b = (float)x[2].Evaluate(y);
                                        float a = (float)x[3].Evaluate(y);
                                        return new Color(r, g, b, a);
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                        }

                        return false;
                    }

                    public bool Validate(string sub, List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 0)
                            return false;
                        if (sub == null || sub == "")
                            return false;

                        NodeValueType[] types = inputs.Select(n => n.ValueType).ToArray();
                        string[] subparts = sub.Trim().ToLower().Split('_');
                        HashSet<char> opts = new HashSet<char>();
                        if (subparts.Length > 1)
                            for (int i = 0; i < subparts[1].Length; i++)
                                opts.Add(subparts[1][i]);

                        string subMethod = subparts[0].ToLower();
                        switch (subMethod) {
                            case "%":
                            case "mix":
                            case "average":
                                if (inputs.Count == 3 
                                        && types[0] == NodeValueType.Color 
                                        && types[1] == NodeValueType.Color 
                                        && types[2] == NodeValueType.Float) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        Color c1 = (Color)x[0].Evaluate(y);
                                        Color c2 = (Color)x[1].Evaluate(y);
                                        float f = (float)x[2].Evaluate(y);
                                        Color res = c1 * (1 - f) + c2 * f;
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = c1.a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (types.All(n => n == NodeValueType.Color)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        var cols = x.Select(n => (Color)n.Evaluate(y)).ToArray();
                                        var res = cols.Aggregate((acc, item) => acc + item) / x.Count;
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = cols[0].a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                            case "+":
                            case "add": 
                                if (inputs.Count == 2
                                        && types.Any(x => x == NodeValueType.Color)
                                        && types.Any(x => x == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        Color c = (types[0] == NodeValueType.Color)
                                            ? (Color)x[0].Evaluate(y)
                                            : (Color)x[1].Evaluate(y);
                                        float f = (types[0] == NodeValueType.Float)
                                            ? (float)x[0].Evaluate(y)
                                            : (float)x[1].Evaluate(y);
                                        Color res = c + new Color(f, f, f, f);
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = c.a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (types.All(n => n == NodeValueType.Color)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        var cols = x.Select(n => (Color)n.Evaluate(y)).ToArray();
                                        var res = cols.Aggregate((acc, item) => acc + item);
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = cols[0].a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                            case "-":
                            case "sub":
                            case "subtract":
                                if (inputs.Count == 2
                                        && types.Any(x => x == NodeValueType.Color)
                                        && types.Any(x => x == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        Color c = (types[0] == NodeValueType.Color)
                                            ? (Color)x[0].Evaluate(y)
                                            : (Color)x[1].Evaluate(y);
                                        float f = (types[0] == NodeValueType.Float)
                                            ? (float)x[0].Evaluate(y)
                                            : (float)x[1].Evaluate(y);
                                        Color res = c - new Color(f, f, f, f);
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = c.a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (types.All(n => n == NodeValueType.Color)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        var cols = x.Select(n => (Color)n.Evaluate(y)).ToArray();
                                        var res = cols.Aggregate((acc, item) => acc - item);
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = cols[0].a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                            case "*":
                            case "mul":
                            case "mult":
                            case "multiply":
                                if (inputs.Count == 2
                                        && types.Any(x => x == NodeValueType.Color)
                                        && types.Any(x => x == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        Color c = (types[0] == NodeValueType.Color) 
                                            ? (Color)x[0].Evaluate(y)
                                            : (Color)x[1].Evaluate(y);
                                        float f = (types[0] == NodeValueType.Float)
                                            ? (float)x[0].Evaluate(y)
                                            : (float)x[1].Evaluate(y);
                                        Color res = c * f;
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = c.a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                if (types.All(n => n == NodeValueType.Color)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        var cols = x.Select(n => (Color)n.Evaluate(y)).ToArray();
                                        var res = cols.Aggregate((acc, item) => acc * item);
                                        if (!opts.Contains('s'))
                                            res = res.ToArray().Select(x => Mathf.Clamp(x, 0, 1)).ToArray().ToColor();
                                        if (!opts.Contains('a'))
                                            res.a = cols[0].a;
                                        return res;
                                    };
                                    valueType = NodeValueType.Color;
                                    return true;
                                }
                                break;
                        }

                        return false;
                    }
                
                    private static bool DefaultNullCheck(List<Node> x, Material y) {
                        foreach (var n in x)
                            if (n.Evaluate(y) == null)
                                return false;
                        return true;
                    }
                }

                private class Vec : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(v|vec|vector)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 1:
                                Node n = inputs[0];
                                if (n.Type == NodeType.Property) {
                                    eval = (x, y) => {
                                        Property p = (Property)x[0];
                                        return p.Evaluate(y, FormulaType.Vector);
                                    };
                                    valueType = NodeValueType.Vector;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Float) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float f = (float)x[0].Evaluate(y);
                                        return new Vector4(f, f, f, f);
                                    };
                                    valueType = NodeValueType.Vector;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Color) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        return (Vector4)(Color)x[0].Evaluate(y);
                                    };
                                    valueType = NodeValueType.Vector;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Vector) {
                                    eval = (x, y) => x[0].Evaluate(y);
                                    valueType = NodeValueType.Vector;
                                    return true;
                                }
                                break;
                            case 4:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float r = (float)x[0].Evaluate(y);
                                        float g = (float)x[1].Evaluate(y);
                                        float b = (float)x[2].Evaluate(y);
                                        float a = (float)x[3].Evaluate(y);
                                        return new Vector4(r, g, b, a);
                                    };
                                    valueType = NodeValueType.Vector;
                                    return true;
                                }
                                break;
                        }

                        return false;
                    }
                    
                    private static bool DefaultNullCheck(List<Node> x, Material y) {
                        foreach (var n in x)
                            if (n.Evaluate(y) == null)
                                return false;
                        return true;
                    }
                }

                private class Tex : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(t|tex|texture)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 1:
                                Node n = inputs[0];
                                if (n.Type == NodeType.Property) {
                                    eval = (x, y) => {
                                        Property p = (Property)x[0];
                                        return p.Evaluate(y, FormulaType.Texture);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Float 
                                        || n.ValueType == NodeValueType.Color
                                        || n.ValueType == NodeValueType.Vector) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        Color c = x[0].ValueType switch {
                                            NodeValueType.Color => (Color)x[0].Evaluate(y),
                                            NodeValueType.Vector => (Color)(Vector4)x[0].Evaluate(y),
                                            NodeValueType.Float => ToCol((float)x[0].Evaluate(y)),
                                            _ => throw new NotImplementedException()
                                        };
                                        return Create(1, 1).BackgroundColor(c).ToTexture2D();

                                        static Color ToCol(float f) => new Color(f, f, f, 1);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Texture) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        return x[0].Evaluate(y);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.TexChannel) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        object chan = x[0].Evaluate(y);
                                        return TexSwizzle(chan, chan, chan, 1);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                break;
                            case 2:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float f1 = (float)x[0].Evaluate(y);
                                        float f2 = (float)x[1].Evaluate(y);
                                        Color c = new Color(f1, f1, f1, f2);
                                        return Create(1, 1).BackgroundColor(c).ToTexture2D();
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (inputs.All(n => n.ValueType == NodeValueType.Float
                                        || n.ValueType == NodeValueType.Color
                                        || n.ValueType == NodeValueType.Vector
                                        || n.ValueType == NodeValueType.Texture
                                        || n.ValueType == NodeValueType.TexChannel)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        object v1 = x[0].Evaluate(y);
                                        object v2 = x[1].Evaluate(y);
                                        return TexSwizzle(v1, v1, v1, v2);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                break;
                            case 3:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float r = (float)x[0].Evaluate(y);
                                        float g = (float)x[1].Evaluate(y);
                                        float b = (float)x[2].Evaluate(y);
                                        Color c = new Color(r, g, b, 1);
                                        return Create(1, 1).BackgroundColor(c).ToTexture2D();
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                if (inputs.All(n => n.ValueType == NodeValueType.Float
                                        || n.ValueType == NodeValueType.Color
                                        || n.ValueType == NodeValueType.Vector
                                        || n.ValueType == NodeValueType.Texture
                                        || n.ValueType == NodeValueType.TexChannel)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        object[] vals = x.Select(n => n.Evaluate(y)).ToArray();
                                        return TexSwizzle(vals[0], vals[1], vals[2], 1);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                break;
                            case 4:
                                if (inputs.All(n => n.ValueType == NodeValueType.Float
                                        || n.ValueType == NodeValueType.Color
                                        || n.ValueType == NodeValueType.Vector
                                        || n.ValueType == NodeValueType.Texture
                                        || n.ValueType == NodeValueType.TexChannel)) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        object[] vals = x.Select(n => n.Evaluate(y)).ToArray();
                                        return TexSwizzle(vals[0], vals[1], vals[2], vals[3]);
                                    };
                                    valueType = NodeValueType.Texture;
                                    return true;
                                }
                                break;
                        }

                        return false;
                    }
                
                    private static bool DefaultNullCheck(List<Node> x, Material y) {
                        foreach (var n in x)
                            if (n.Evaluate(y) == null)
                                return false;
                        return true;
                    }
                }

                private class Bool : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(k|kw|keyword|b|bool|boolean)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 1:
                                Node n = inputs[0];
                                if (n.Type == NodeType.Property) {
                                    eval = (x, y) => {
                                        Property p = (Property)x[0];
                                        return p.Evaluate(y, FormulaType.Keyword);
                                    };
                                    valueType = NodeValueType.Boolean;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Boolean) {
                                    eval = (x, y) => x[0].Evaluate(y) ?? false;
                                    valueType = NodeValueType.Boolean;
                                    return true;
                                }
                                if (n.ValueType == NodeValueType.Float) {
                                    eval = (x, y) => {
                                        if (!DefaultNullCheck(x, y)) return null;
                                        float v = (float)(x[0].Evaluate(y) ?? 0);
                                        return Mathf.Abs(v) > 1E-05;
                                    };
                                    valueType = NodeValueType.Boolean;
                                    return true;
                                }

                                eval = (x, y) => x[0].Evaluate(y) != null;
                                valueType = NodeValueType.Boolean;
                                return true;
                        }

                        return false;
                    }
                
                    private static bool DefaultNullCheck(List<Node> x, Material y) {
                        foreach (var n in x)
                            if (n.Evaluate(y) == null)
                                return false;
                        return true;
                    }
                }

                private class Dot : IMethodFunc, ISubMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^$"; }

                    private static readonly Dictionary<string, int> subidxs = new Dictionary<string, int> {
                        { "r", 0 }, { "g", 1 }, { "b", 2 }, { "a", 3 },
                        { "x", 0 }, { "y", 1 }, { "z", 2 }, { "w", 3 }
                    };

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        throw new ArgumentException("Dot only supports submethods!");
                    }

                    public bool Validate(string sub, List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count == 0)
                            return false;
                        if (sub == null || sub == "")
                            return false;

                        NodeValueType[] types = inputs.Select(n => n.ValueType).ToArray();
                        string[] subparts = sub.Trim().ToLower().Split('_');
                        HashSet<char> opts = new HashSet<char>();
                        if (subparts.Length > 1)
                            for (int i = 0; i < subparts[1].Length; i++)
                                opts.Add(subparts[1][i]);

                        string subMethod = subparts[0].ToLower();
                        switch (inputs.Count) {
                            case 1: {
                                Node n = inputs[0];
                                NodeValueType t = n.ValueType;
                                switch (subMethod) {
                                    case "r": case "g": case "b": case "a":
                                    case "x": case "y": case "z": case "w":
                                        if (t == NodeValueType.Color || t == NodeValueType.Vector) {
                                            eval = (x, y) => {
                                                float[] a;
                                                if (x[0].ValueType == NodeValueType.Color)
                                                    a = ((Color)x[0].Evaluate(y)).ToArray();
                                                else a = ((Vector4)x[0].Evaluate(y)).ToArray();
                                                return a[subidxs[subMethod]];
                                            };
                                            valueType = NodeValueType.Float;
                                            return true;
                                        }
                                        if (t == NodeValueType.Texture) {
                                            eval = (x, y) => {
                                                var t = (Texture)x[0].Evaluate(y);
                                                return new TexChannel(t, subidxs[subMethod]);
                                            };
                                            valueType = NodeValueType.TexChannel;
                                            return true;
                                        }
                                        break;
                                }
                                break;
                            }
                            case 2: {
                                NodeValueType t1 = inputs[0].ValueType;
                                NodeValueType t2 = inputs[1].ValueType;
                                switch (subMethod) {
                                    case "r": case "g": case "b": case "a":
                                    case "x": case "y": case "z": case "w":
                                        if ((t1 == NodeValueType.Color || t1 == NodeValueType.Vector)
                                                && t2 == NodeValueType.Float) {
                                            eval = (x, y) => {
                                                float val = (float)x[1].Evaluate(y);
                                                float[] a;
                                                if (t1 == NodeValueType.Color)
                                                    a = ((Color)x[0].Evaluate(y)).ToArray();
                                                else a = ((Vector4)x[0].Evaluate(y)).ToArray();
                                                a[subidxs[subMethod]] = val;
                                                return t1 == NodeValueType.Color
                                                    ? (object)a.ToColor()
                                                    : a.ToVector();
                                            };
                                            valueType = t1;
                                            return true;
                                        }
                                        if (t1 == NodeValueType.Texture 
                                                && (t2 == NodeValueType.Float 
                                                    || t2 == NodeValueType.Color
                                                    || t2 == NodeValueType.Vector
                                                    || t2 == NodeValueType.Texture
                                                    || t2 == NodeValueType.TexChannel)) {
                                            eval = (x, y) => {
                                                object tex = x[0].Evaluate(y);
                                                object val = x[1].Evaluate(y);
                                                object[] chans = new object[4] { tex, tex, tex, tex };
                                                chans[subidxs[subMethod]] = val;
                                                return TexSwizzle(chans[0], chans[1], chans[2], chans[3]);
                                            };
                                            valueType = NodeValueType.Texture;
                                            return true;
                                        }
                                        break;
                                }
                                break;
                            }
                        }
                        return false;
                    }
                }

                private class If : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(\?|if|branch)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        switch (inputs.Count) {
                            case 2: {
                                NodeValueType tCond = inputs[0].ValueType;
                                NodeValueType tVal = inputs[1].ValueType;
                                eval = (x, y) => {
                                    object branchVal = x[0].Evaluate(y);
                                    bool doBranch = tCond switch {
                                        NodeValueType.Float => branchVal != null && Mathf.Abs((float)branchVal) > 1E-05,
                                        NodeValueType.Boolean => branchVal != null && (bool)branchVal,
                                        _ => branchVal != null
                                    };

                                    return doBranch ? x[1].Evaluate(y) : null;
                                };
                                valueType = tVal;
                                return true;
                            }
                            case 3: {
                                if (inputs[1].ValueType != inputs[2].ValueType)
                                    return false;
                                
                                eval = (x, y) => {
                                    object branchVal = x[0].Evaluate(y);
                                    bool doBranch = x[0].ValueType switch {
                                        NodeValueType.Float => branchVal != null && Mathf.Abs((float)branchVal) > 1E-05,
                                        NodeValueType.Boolean => branchVal != null && (bool)branchVal,
                                        _ => branchVal != null
                                    };

                                    return doBranch ? x[1].Evaluate(y) : x[2].Evaluate(y);
                                };
                                
                                valueType = inputs[1].ValueType;
                                return true;
                            }
                        }

                        return false;
                    }
                }

                private class Equal : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(=|eq|equals)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count < 2)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        if (inputs.All(n => n.ValueType == t)) {
                            eval = (x, y) => {
                                var vals = x.Select(n => n.Evaluate(y)).ToArray();
                                if (vals[0] == null)
                                    return vals.All(val => val == null);
                                
                                switch (t) {
                                    case NodeValueType.Float:
                                        float f = (float)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return false;
                                            if (Mathf.Abs(f - (float)vals[i]) >= 1E-05) return false;
                                        }
                                        return true;
                                    case NodeValueType.Color:
                                        Color c = (Color)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return false;
                                            if (!c.Matches((Color)vals[i])) return false;
                                        }
                                        return true;
                                    case NodeValueType.Vector:
                                        Vector4 v = (Vector4)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return false;
                                            if (!v.Matches((Vector4)vals[i])) return false;
                                        }
                                        return true;
                                    case NodeValueType.Boolean:
                                        bool b = (bool)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return false;
                                            if (b != (bool)vals[i]) return false;
                                        }
                                        return true;
                                }
                                return false;
                            };
                            valueType = NodeValueType.Boolean;
                            return true;
                        }

                        valueType = NodeValueType.Boolean;
                        eval = (x, y) => false;
                        return true;
                    }
                }

                private class NotEqual : IMethodFunc {
                    public bool IsNullSensitive { get => false; }
                    public string NamePattern { get => @"^(!=|neq|notequals)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count < 2)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        valueType = t;

                        if (inputs.All(n => n.ValueType == t)) {
                            eval = (x, y) => {
                                var vals = x.Select(n => n.Evaluate(y)).ToArray();
                                if (vals[0] == null)
                                    return vals.Any(val => val != null);

                                switch (t) {
                                    case NodeValueType.Float:
                                        float f = (float)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return true;
                                            if (Mathf.Abs(f - (float)vals[i]) < 1E-05) return false;
                                        }
                                        return true;
                                    case NodeValueType.Color:
                                        Color c = (Color)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return true;
                                            if (c.Matches((Color)vals[i])) return false;
                                        }
                                        return true;
                                    case NodeValueType.Vector:
                                        Vector4 v = (Vector4)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return true;
                                            if (v.Matches((Vector4)vals[i])) return false;
                                        }
                                        return true;
                                    case NodeValueType.Boolean:
                                        bool b = (bool)vals[0];
                                        for (int i = 1; i < vals.Length; i++) {
                                            if (vals[i] == null) return true;
                                            if (b == (bool)vals[i]) return false;
                                        }
                                        return true;
                                    default:
                                        return true;
                                }
                            };
                            valueType = NodeValueType.Boolean;
                            return true;
                        }

                        valueType = NodeValueType.Boolean;
                        eval = (x, y) => true;
                        return true;
                    }
                }

                private class LT : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(<|lt|less)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 2)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        if (t != NodeValueType.Float)
                            return false;

                        if (inputs.All(n => n.ValueType == t)) {
                            eval = (x, y) => {
                                float f1 = (float)x[0].Evaluate(y);
                                float f2 = (float)x[1].Evaluate(y);
                                return f1 < f2;
                            };
                            valueType = NodeValueType.Boolean;
                            return true;
                        }

                        return false;
                    }
                }

                private class GT : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(>|gt|more)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 2)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        if (t != NodeValueType.Float)
                            return false;

                        if (inputs.All(n => n.ValueType == t)) {
                            eval = (x, y) => {
                                float f1 = (float)x[0].Evaluate(y);
                                float f2 = (float)x[1].Evaluate(y);
                                return f1 > f2;
                            };
                            valueType = NodeValueType.Boolean;
                            return true;
                        }

                        return false;
                    }
                }

                private class LE : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(<=|le|lesseq)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 2)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        if (t != NodeValueType.Float)
                            return false;

                        if (inputs.All(n => n.ValueType == t)) {
                            eval = (x, y) => {
                                float f1 = (float)x[0].Evaluate(y);
                                float f2 = (float)x[1].Evaluate(y);
                                return f1 <= f2;
                            };
                            valueType = NodeValueType.Boolean;
                            return true;
                        }

                        return false;
                    }
                }

                private class GE : IMethodFunc {
                    public bool IsNullSensitive { get => true; }
                    public string NamePattern { get => @"^(>=|ge|moreeq)$"; }

                    public bool Validate(List<Node> inputs, out Func<List<Node>, Material, object> eval, out NodeValueType valueType) {
                        eval = (x, y) => throw new NotImplementedException();
                        valueType = NodeValueType.Unknown;

                        if (inputs.Count != 2)
                            return false;

                        NodeValueType t = inputs[0].ValueType;
                        if (t != NodeValueType.Float)
                            return false;

                        if (inputs.All(n => n.ValueType == t)) {
                            eval = (x, y) => {
                                float f1 = (float)x[0].Evaluate(y);
                                float f2 = (float)x[1].Evaluate(y);
                                return f1 >= f2;
                            };
                            valueType = NodeValueType.Boolean;
                            return true;
                        }

                        return false;
                    }
                }
            }
        }

        internal static void Patch(Harmony harmony) {
            harmony.PatchAll(typeof(Hooks));
        }

        internal static class Hooks {
            internal static bool migrating = false;
            
            [HarmonyPrefix]
            [HarmonyPatch(typeof(MaterialEditorCharaController), "SetMaterialShader")]
            private static void MaterialEditorCharaControllerBeforeSetMaterialShader(MaterialEditorCharaController __instance, int slot, ObjectType objectType, Material material, string shaderName, ref Dictionary<string, MigrationValue> __state) {
                __state = null;
                string nowShader = material.shader.NameFormatted();
                if (nowShader == shaderName)
                    return;

                ConstructCharaMigrationValues(__instance, slot, objectType, material, ref __state, nowShader, shaderName);
            }
            
            [HarmonyPrefix]
            [HarmonyPatch(typeof(SceneController), "SetMaterialShader")]
            private static void SceneControllerBeforeSetMaterialShader(SceneController __instance, int id, Material material, string shaderName, ref Dictionary<string, MigrationValue> __state) {
                __state = null;
                string nowShader = material.shader.NameFormatted();
                if (nowShader == shaderName)
                    return;
                
                ConstructSceneMigrationValues(__instance, id, material, ref __state, nowShader, shaderName);
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(MaterialEditorCharaController), "RemoveMaterialShader")]
            private static void MaterialEditorCharaControllerBeforeRemoveMaterialShader(MaterialEditorCharaController __instance, int slot, ObjectType objectType, Material material, GameObject go, ref Dictionary<string, MigrationValue> __state) {
                __state = null;
                string nowShader = material.shader.NameFormatted();
                string nextShader = __instance.GetMaterialShaderOriginal(slot, objectType, material, go);
                if (nowShader == nextShader)
                    return;

                ConstructCharaMigrationValues(__instance, slot, objectType, material, ref __state, nowShader, nextShader);
            }

            [HarmonyPrefix]
            [HarmonyPatch(typeof(SceneController), "RemoveMaterialShader")]
            private static void SceneControllerBeforeRemoveMaterialShader(SceneController __instance, int id, Material material, ref Dictionary<string, MigrationValue> __state) {
                __state = null;
                string nowShader = material.shader.NameFormatted();
                string nextShader = __instance.GetMaterialShaderOriginal(id, material);
                if (nowShader == nextShader)
                    return;

                ConstructSceneMigrationValues(__instance, id, material, ref __state, nowShader, nextShader);
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(MaterialEditorCharaController), "SetMaterialShader")]
            [HarmonyPatch(typeof(MaterialEditorCharaController), "RemoveMaterialShader")]
            private static void MaterialEditorCharaControllerAfterSetMaterialShader(MaterialEditorCharaController __instance, int slot, ObjectType objectType, Material material, GameObject go, bool setProperty, ref Dictionary<string, MigrationValue> __state) {
                if (migrating == false) return;
                if (__state == null || __state.Count == 0) {
                    migrating = false;
                    return;
                }

                try {
                    ApplyCharaMigrationValues(__state, __instance, slot, objectType, material, go, setProperty);
                } finally {
                    migrating = false;
                }
            }

            [HarmonyPostfix]
            [HarmonyPatch(typeof(SceneController), "SetMaterialShader")]
            [HarmonyPatch(typeof(SceneController), "RemoveMaterialShader")]
            private static void SceneControllerAfterSetMaterialShader(SceneController __instance, int id, Material material, bool setProperty, ref Dictionary<string, MigrationValue> __state) {
                if (__state == null || __state.Count == 0) {
                    migrating = false;
                    return;
                }

                try {
                    ApplySceneMigrationValues(__state, __instance, id, material, setProperty);
                } finally {
                    migrating = false;
                }
            }

            private static void ConstructCharaMigrationValues(MaterialEditorCharaController ctrl, int slot, ObjectType objectType, Material material, ref Dictionary<string, MigrationValue> __state, string nowShader, string nextShader) {
                try {
                    migrating = true;
                    __state = new Dictionary<string, MigrationValue>();
                    foreach (var config in ConfigManager.ActiveMigrations)
                        if (migrations.TryGetValue(config, out var migrationsFrom))
                            if (migrationsFrom.TryGetValue(nowShader, out var migrationsTo))
                                if (migrationsTo.TryGetValue(nextShader, out var migration))
                                    foreach (var kvp in GetMigrationValues(material, migration, getMETexBytes))
                                        __state[kvp.Key] = kvp.Value;
                } catch {
                    migrating = false;
                    __state = null;
                }

                if (__state.Count == 0) {
                    migrating = false;
                    __state = null;
                }

                byte[] getMETexBytes(string x) {
                    var prop = ctrl.MaterialTexturePropertyList.FirstOrDefault(
                        y => y.ObjectType == objectType && y.Slot == slot
                        && y.CoordinateIndex == GetCoordinateIndex(ctrl, objectType)
                        && y.MaterialName == material.NameFormatted() && y.Property == x);
                    if (prop == null || !prop.TexID.HasValue)
                        return null;
                    if (ctrl.TextureDictionary.TryGetValue(prop.TexID.Value, out var container))
                        return container.Data;
                    else
                        return null;
                }
            }

            private static void ConstructSceneMigrationValues(SceneController ctrl, int id, Material material, ref Dictionary<string, MigrationValue> __state, string nowShader, string nextShader) {
                try {
                    migrating = true;
                    __state = new Dictionary<string, MigrationValue>();
                    foreach (var config in ConfigManager.ActiveMigrations)
                        if (migrations.TryGetValue(config, out var migrationsFrom))
                            if (migrationsFrom.TryGetValue(nowShader, out var migrationsTo))
                                if (migrationsTo.TryGetValue(nextShader, out var migration))
                                    foreach (var kvp in GetMigrationValues(material, migration, getMETexBytes))
                                        __state[kvp.Key] = kvp.Value;
                } catch {
                    migrating = false;
                    __state = null;
                }

                if (__state.Count == 0) {
                    migrating = false;
                    __state = null;
                }

                byte[] getMETexBytes(string x) {
                    var prop = ctrl.MaterialTexturePropertyList.FirstOrDefault(
                        y => y.ID == id && y.MaterialName == material.NameFormatted() && y.Property == x);
                    if (prop == null || !prop.TexID.HasValue)
                        return null;
                    if (SceneController.TextureDictionary.TryGetValue(prop.TexID.Value, out var container))
                        return container.Data;
                    else
                        return null;
                }
            }

            private static Dictionary<string, MigrationValue> GetMigrationValues(Material mat, Migration migration, Func<string, byte[]> getMETexBytes) {
                var result = new Dictionary<string, MigrationValue>();

                foreach (var formula in migration.Formulas) {
                    try {
                        var val = formula.Evaluate(mat);
                        if (val != null) {
                            if (!result.TryGetValue(formula.Name, out MigrationValue migVal))
                                migVal = new MigrationValue(formula.Type, val);

                            switch (formula.Type) {
                                case FormulaType.Texture:
                                    var matches = Regex.Matches(formula.Root.Raw, @"(?<=[^\w]?)_\w+");
                                    for (int i = 0; i < matches.Count; i++) {
                                        var match = matches[i];
                                        if (!match.Success) continue;
                                        if (!mat.HasProperty(match.Value)) continue;
                                        Texture tex = mat.GetTexture(match.Value);
                                        if (tex == (Texture)val) {
                                            byte[] meBytes = getMETexBytes(match.Value.Substring(1));
                                            if (meBytes != null) {
                                                migVal.TexBytes = meBytes;
                                                migVal.Value = null;
                                            }
                                            if (!migVal.TexST.HasValue) {
                                                var s = mat.GetTextureScale(match.Value);
                                                var t = mat.GetTextureOffset(match.Value);
                                                migVal.TexST = new Vector4(s.x, s.y, t.x, t.y);
                                            }
                                            break;
                                        }
                                    }
                                    break;
                                case FormulaType.TexST:
                                    migVal.Type = FormulaType.Texture;
                                    if (migVal.Value is Vector4)
                                        migVal.Value = null;
                                    migVal.TexST = (Vector4)val;
                                    break;
                                default:
                                    break;
                            }

                            if (migVal.Value is RenderTexture rt && rt.depth == 0) {
                                migVal.Value = rt.To2D();
                            }
                            result[formula.Name] = migVal;
                        }
                    } catch (Exception e) {
                        Log.Error($"Error while migrating '{mat.NameFormatted()}' from '{migration.From}' to '{migration.To}' on {formula.Type} formula for '{formula.Name}':\n{formula.Root.Raw}");
                        Log.Error(e);
                        Log.Message($"[VSharper] Migration encountered an error and {formula.Name} ({formula.Type}) could not be applied to!");
                        result = null;
                    }
                }

                return result;
            }

            private static void ApplyCharaMigrationValues(Dictionary<string, MigrationValue> values, MaterialEditorCharaController ctrl, int slot, ObjectType objectType, Material material, GameObject go, bool setProperty) {
                foreach (var kvp in values.Where(x => x.Value.Type == FormulaType.Keyword))
                    ctrl.SetMaterialKeywordProperty(slot, objectType, material, kvp.Key, (bool)kvp.Value.Value, go, setProperty);
                foreach (var kvp in values.Where(x => x.Value.Type != FormulaType.Keyword)) {
                    if (kvp.Value.Value == null && kvp.Value.TexBytes == null) continue;
                    switch (kvp.Value.Type) {
                        case FormulaType.Float:
                            ctrl.SetMaterialFloatProperty(slot, objectType, material, kvp.Key, (float)kvp.Value.Value, go, setProperty);
                            break;
                        case FormulaType.Color:
                            ctrl.SetMaterialColorProperty(slot, objectType, material, kvp.Key, (Color)kvp.Value.Value, go, setProperty);
                            break;
                        case FormulaType.TexST:
                            Vector4 vec = (Vector4)kvp.Value.Value;
                            ctrl.SetMaterialTextureScale(slot, objectType, material, kvp.Key, new Vector2(vec.x, vec.y), go, setProperty);
                            ctrl.SetMaterialTextureOffset(slot, objectType, material, kvp.Key, new Vector2(vec.z, vec.w), go, setProperty);
                            break;
                        case FormulaType.Vector:
                            // This might not work
                            ctrl.SetMaterialColorProperty(slot, objectType, material, kvp.Key, (Vector4)kvp.Value.Value, go, setProperty);
                            break;
                        case FormulaType.Texture:
                            if (kvp.Value.TexST.HasValue) {
                                Vector2 s = new Vector2(kvp.Value.TexST.Value.x, kvp.Value.TexST.Value.y);
                                ctrl.SetMaterialTextureScale(slot, objectType, material, kvp.Key, s, go, setProperty);
                                Vector2 t = new Vector2(kvp.Value.TexST.Value.z, kvp.Value.TexST.Value.w);
                                ctrl.SetMaterialTextureOffset(slot, objectType, material, kvp.Key, t, go, setProperty);
                            }
                            
                            if (kvp.Value.TexBytes != null) {
                                ctrl.SetMaterialTexture(slot, objectType, material, kvp.Key, kvp.Value.TexBytes, go);
                            } else {
                                Texture tex = (Texture)kvp.Value.Value;
                                if (tex is Texture2D t2d)
                                    // ctrl.SetMaterialTexture(slot, objectType, material, kvp.Key, t2d.ToWebP(95), go);
                                    ctrl.SetMaterialTexture(slot, objectType, material, kvp.Key, Encode(t2d), go);
                                else if (tex is Cubemap tc)
                                    ctrl.SetMaterialTexture(slot, objectType, material, kvp.Key, Encode(tc.ToTexture2D()), go);
                                else if (tex is RenderTexture rt && rt.depth == 0)
                                    ctrl.SetMaterialTexture(slot, objectType, material, kvp.Key, Encode(rt.To2D()), go);
                                else {
                                    Log.Warning($"Tried applying unsupported {tex.GetType()} to '{kvp.Key}' Texture property!");
                                    Log.Message("[VSharper] Only 2D Textures are supported in Migrations!");
                                }
                            }

                            break;
                        default:
                            Log.Error($"Unimplemented formula type application: {kvp.Value.Value}");
                            break;
                    }
                }
            }

            private static void ApplySceneMigrationValues(Dictionary<string, MigrationValue> values, SceneController ctrl, int id, Material material, bool setProperty) {
                foreach (var kvp in values.Where(x => x.Value.Type == FormulaType.Keyword))
                    ctrl.SetMaterialKeywordProperty(id, material, kvp.Key, (bool)kvp.Value.Value, setProperty);
                foreach (var kvp in values.Where(x => x.Value.Type != FormulaType.Keyword)) {
                    switch (kvp.Value.Type) {
                        case FormulaType.Float:
                            ctrl.SetMaterialFloatProperty(id, material, kvp.Key, (float)kvp.Value.Value, setProperty);
                            break;
                        case FormulaType.Color:
                            ctrl.SetMaterialColorProperty(id, material, kvp.Key, (Color)kvp.Value.Value);
                            break;
                        case FormulaType.TexST:
                            Vector4 vec = (Vector4)kvp.Value.Value;
                            ctrl.SetMaterialTextureScale(id, material, kvp.Key, new Vector2(vec.x, vec.y), setProperty);
                            ctrl.SetMaterialTextureOffset(id, material, kvp.Key, new Vector2(vec.z, vec.w), setProperty);
                            break;
                        case FormulaType.Vector:
                            // This might not work
                            ctrl.SetMaterialColorProperty(id, material, kvp.Key, (Vector4)kvp.Value.Value, setProperty);
                            break;
                        case FormulaType.Texture:
                            if (kvp.Value.TexST.HasValue) {
                                Vector2 s = new Vector2(kvp.Value.TexST.Value.x, kvp.Value.TexST.Value.y);
                                ctrl.SetMaterialTextureScale(id, material, kvp.Key, s, setProperty);
                                Vector2 t = new Vector2(kvp.Value.TexST.Value.z, kvp.Value.TexST.Value.w);
                                ctrl.SetMaterialTextureOffset(id, material, kvp.Key, t, setProperty);
                            }

                            if (kvp.Value.TexBytes != null) {
                                ctrl.SetMaterialTexture(id, material, kvp.Key, kvp.Value.TexBytes);
                            } else {
                                Texture tex = (Texture)kvp.Value.Value;
                                if (tex is Texture2D t2d)
                                    ctrl.SetMaterialTexture(id, material, kvp.Key, t2d.ToWebP(95));
                                else if (tex is Cubemap tc)
                                    ctrl.SetMaterialTexture(id, material, kvp.Key, tc.ToTexture2D().ToWebP(95));
                                else if (tex is RenderTexture rt && rt.depth == 0)
                                    ctrl.SetMaterialTexture(id, material, kvp.Key, rt.To2D().ToWebP(95));
                                else {
                                    Log.Warning($"Tried applying unsupported {tex.GetType()} to Texture property!");
                                    Log.Message("[VSharper] Only 2D Textures are supported in Migrations!");
                                }
                            }
                            break;
                        default:
                            Log.Error($"Unimplemented formula type application: {kvp.Value.Value}");
                            break;
                    }
                }
            }

            private static byte[] Encode(Texture2D t) {
                switch (VSharper.EncodeType.Value) {
                    case VSharper.TexEncodeType.Webp:
                        int q = VSharper.EncodeQuality.Value;
                        return t.ToWebP(q == 100 ? -1 : q);
                    case VSharper.TexEncodeType.Png:
                    default:
                        return t.EncodeToPNG();
                }
            }

            private static int GetCoordinateIndex(MaterialEditorCharaController ctrl, ObjectType objectType) {
                if (objectType == ObjectType.Accessory || objectType == ObjectType.Clothing)
                    return ctrl.CurrentCoordinateIndex;
                return 0;
            }

            private struct MigrationValue {
                public FormulaType Type;
                public object Value;
                public byte[] TexBytes;
                public Vector4? TexST;

                public MigrationValue(FormulaType type, object value) {
                    Type = type;
                    Value = value;
                    TexBytes = null;
                    TexST = null;
                }

                public MigrationValue(byte[] texBytes) {
                    Type = FormulaType.Texture;
                    Value = null;
                    TexBytes = texBytes;
                    TexST = null;
                }
            }
        }

        public struct TexChannel {
            public Texture tex;
            public int ch;

            public TexChannel(Texture t, int c) {
                tex = t;
                ch = c;
            }
        }

        public enum FormulaType {
            Float,
            Color,
            Vector,
            Texture,
            TexST,
            Keyword
        }

        public enum NodeType {
            Literal,
            Property,
            Method
        }

        public enum NodeValueType {
            Unknown,
            Float,
            Color,
            Vector,
            Texture,
            TexChannel,
            Boolean
        }
    }

    public class MigrationTemplate : Migration {
        public string Name { get; private set; }
        public MigrationTemplate(XElement root, Dictionary<string, Migration> templates) 
                : base(root, null, templates, true) {
            string name = root.Attribute("Name")?.Value;
            if (name == null || name == "")
                throw new ArgumentException("Template has to have a Name assigned!");
            Name = name;
        }
    }
}
