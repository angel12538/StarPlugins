using static TexFac.Buffered.TextureFactory;
using static VSharper.Features.Migration;
using System.Collections.Generic;
using VSharper.Features;
using UnityEngine;
using Common.Core;

namespace VSharper.Tests {
    public static class MigrationTest {
        private static readonly Dictionary<string, Texture2D> texes = new Dictionary<string, Texture2D> {
            { "red", Create(1).BackgroundColor(Color.red).ToTexture2D() },
            { "green", Create(1).BackgroundColor(Color.green).ToTexture2D() },
            { "blue", Create(1).BackgroundColor(Color.blue).ToTexture2D() },
            { "cyan", Create(1).BackgroundColor(Color.cyan).ToTexture2D() },
            { "magenta", Create(1).BackgroundColor(Color.magenta).ToTexture2D() },
            { "yellow", Create(1).BackgroundColor(new Color(1, 1, 0, 1)).ToTexture2D() }, // Color.yellow is wrong
            { "black", Create(1).BackgroundColor(Color.black).ToTexture2D() },
            { "white", Create(1).BackgroundColor(Color.white).ToTexture2D() },
            { "clear", Create(1).BackgroundColor(Color.clear).ToTexture2D() }
        };

        public static readonly Material testMat;
        private static readonly List<TestCase> tests = new List<TestCase> {
            // Property
            new TestCase(FormulaType.Float, 0.5f, "_Num"),
            new TestCase(FormulaType.Color, new Color(0.25f, 0.5f, 0.75f, 1), "_Col"),
            new TestCase(FormulaType.Vector, new Vector4(0.1f, 0.4f, 0.9f, 1), "_Vec"),
            new TestCase(FormulaType.Texture, texes["red"], "_Tex"),
            new TestCase(FormulaType.TexST, new Vector4(1, 0.5f, 0.25f, 0.75f), "_Tex"),
            new TestCase(FormulaType.Keyword, true, "_KW"),
            // Literal
            new TestCase(FormulaType.Float, 0f, "0"),
            new TestCase(FormulaType.Float, -3.75f, "-3.75"),
            new TestCase(FormulaType.Float, 4.99999999f, "4.99999999"),
            new TestCase(FormulaType.Color, Color.clear, "#clear"),
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 1), "#yellow"),
            new TestCase(FormulaType.Texture, texes["red"], "#t_red"),
            new TestCase(FormulaType.Texture, texes["white"], "#t_white"),
            new TestCase(FormulaType.Vector, new Vector4(0, 0, 0, 0), "#v_zero"),
            new TestCase(FormulaType.Vector, new Vector4(1, 1, 1, 0), "#v_xyz"),
            new TestCase(FormulaType.Keyword, true, "true"),
            // Methods
            // Add
            new TestCase(FormulaType.Float, 3f, "(+ 1 2)"),
            new TestCase(FormulaType.Float, 10f, "(+ 1 2 3 4)"),
            new TestCase(FormulaType.Color, new Color(1, 1, 1, 3), "(+ #red #blue #green)"),
            new TestCase(FormulaType.Vector, new Vector4(1, 0, 1, 0), "(+ #v_x #v_z)"),
            new TestCase(FormulaType.Texture, texes["magenta"], "(+ #t_red #t_blue)"),
            new TestCase(FormulaType.Texture, texes["magenta"], "(+ #t_red #blue)"),
            new TestCase(FormulaType.Texture, Tex(1, 0.5f, 0.5f, 1), "(+ #t_red 0.5)"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0.4f, 0.4f, 0.4f), "(+ #t_clear (.g (* #t_green 0.4)))"),
            new TestCase(FormulaType.Texture, Tex(0.7f, 0.7f, 0.7f, 1), "(t (+ (* 0.2 (.r #t_red)) 0.5))"),
            new TestCase(FormulaType.Texture, Tex(1, 1, 2, 1), "(+ (.r #t_red) #blue)"),
            // Method Compositing
            new TestCase(FormulaType.Float, 21f, "(+ 1 2 (+ 3 4 (+ 5 6)))"),
            // Subtract
            new TestCase(FormulaType.Float, 1f, "(- 2 1)"),
            new TestCase(FormulaType.Float, 0f, "(- 4 1 1 1 1)"),
            new TestCase(FormulaType.Float, 2f, "(sub 4 2)"),
            new TestCase(FormulaType.Float, 3f, "(subtract 6 3)"),
            new TestCase(FormulaType.Color, new Color(1, 0, 0, 0), "(- #magenta #blue)"),
            new TestCase(FormulaType.Vector, new Vector4(0, 0, 0, 1), "(- #v_xw #v_x)"),
            new TestCase(FormulaType.Texture, Tex(0, 0, 1, 0), "(- #t_magenta #t_red)"),
            new TestCase(FormulaType.Float, -1f, "(- 1)"),
            new TestCase(FormulaType.Color, new Color(-1, 0, 0, -1), "(- #red)"),
            new TestCase(FormulaType.Vector, new Vector4(-1, -1, 0, 0), "(- #v_xy)"),
            new TestCase(FormulaType.Texture, Tex(0.5f, 0, 0, 0.5f), "(- #t_red 0.5)"),
            new TestCase(FormulaType.Texture, Tex(0.3f, 0, 0, 1f), "(- #t_red (c 0.7 0 0 0))"),
            new TestCase(FormulaType.Texture, Tex(0.8f, 0, 0, 0.8f), "(- #t_red (.r (t 0.2 0.4 0.6 0.8)))"),
            new TestCase(FormulaType.Texture, Tex(0.1f, 0.6f, 0.85f, 0.5f), "(- 1 (t 0.9 0.4 0.15 0.5))"),
            new TestCase(FormulaType.Texture, Tex(0.3f, 0.3f, 0.3f, 1), "(t (- (.r #t_red) 0.7))"),
            new TestCase(FormulaType.Texture, Tex(1, 1, 0.6f, 0.6f), "(t (- (.r #t_red) (* 0.4 #blue)))"),
            new TestCase(FormulaType.Texture, Tex(0, 0, 0.3f, 0.3f), "(t (- #blue (* 0.7 (.r #t_red))))"),
            // Multiply
            new TestCase(FormulaType.Float, 6f, "(* 2 3)"),
            new TestCase(FormulaType.Float, 120f, "(* 2 3 4 5)"),
            new TestCase(FormulaType.Float, 9f, "(× 3 3)"),
            new TestCase(FormulaType.Float, 12f, "(x 4 3)"),
            new TestCase(FormulaType.Float, 15f, "(mul 5 3)"),
            new TestCase(FormulaType.Float, 18f, "(mult 6 3)"),
            new TestCase(FormulaType.Float, 21f, "(multiply 7 3)"),
            new TestCase(FormulaType.Keyword, false, "(* true false)"),
            new TestCase(FormulaType.Keyword, true, "(* true true)"),
            new TestCase(FormulaType.Keyword, false, "(* false false)"),
            new TestCase(FormulaType.Color, Color.red, "(* #magenta #yellow)"),
            new TestCase(FormulaType.Vector, new Vector4(0, 1, 1, 0), "(* #v_xyz #v_yzw)"),
            new TestCase(FormulaType.Texture, texes["red"], "(* #t_magenta #t_yellow)"),
            new TestCase(FormulaType.Color, new Color(0.5f, 0, 0.5f, 0.5f), "(* #magenta 0.5)"),
            new TestCase(FormulaType.Vector, new Vector4(2, 0, 0, 0), "(* #v_x 2)"),
            new TestCase(FormulaType.Texture, Tex(0.5f, 0, 0, 0.5f), "(* #t_red 0.5)"),
            new TestCase(FormulaType.Texture, Tex(0.7f, 0, 0, 0.7f), "(* #t_red (* #red 0.7))"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0, 0, 0.4f), "(* #t_red (.r (* #red 0.4)))"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0.4f, 0.4f, 1), "(t (.r (* #t_red 0.4)))"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0.6f, 0.8f, 1), "(* (.r #t_red) (c 0.4 0.6 0.8))"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0.4f, 0.4f, 1), "(t (* (.r #t_red) 0.4))"),
            new TestCase(FormulaType.Texture, Tex(0.2f, 0.2f, 0.2f, 1), "(t (* (.r (* #t_red 0.5)) (.g (* #t_green 0.4))))"),
            // Divide
            new TestCase(FormulaType.Float, 2.5f, "(/ 5 2)"),
            new TestCase(FormulaType.Float, 3.5f, "(div 7 2)"),
            new TestCase(FormulaType.Float, 4.5f, "(divide 9 2)"),
            new TestCase(FormulaType.Vector, new Vector4(1.5f, 1.5f, 1.5f, 1.5f), "(/ (* #v_xyzw 3) (* #v_xyzw 2))"),
            new TestCase(FormulaType.Vector, new Vector4(1.5f, 1.5f, 1.5f, 1.5f), "(/ (* #v_xyzw 3) 2)"),
            new TestCase(FormulaType.Color, new Color(0.5f, 0.5f, 0.5f, 0.5f), "(/ #white 2)"),
            new TestCase(FormulaType.Texture, Tex(0.333f, 0, 0, 0.333f), "(/ #t_red 3)"),
            // And
            new TestCase(FormulaType.Keyword, true, "(and true true)"),
            new TestCase(FormulaType.Keyword, true, "(& true true)"),
            new TestCase(FormulaType.Keyword, true, "(&& true true)"),
            new TestCase(FormulaType.Keyword, false, "(and true false)"),
            new TestCase(FormulaType.Keyword, false, "(and false false)"),
            new TestCase(FormulaType.Keyword, false, "(and true true true false)"),
            // Or
            new TestCase(FormulaType.Keyword, true, "(or true true)"),
            new TestCase(FormulaType.Keyword, true, "(| true true)"),
            new TestCase(FormulaType.Keyword, true, "(|| true true)"),
            new TestCase(FormulaType.Keyword, true, "(or true false)"),
            new TestCase(FormulaType.Keyword, false, "(or false false)"),
            new TestCase(FormulaType.Keyword, true, "(or false false false true)"),
            // Not
            new TestCase(FormulaType.Keyword, false, "(not true)"),
            new TestCase(FormulaType.Keyword, false, "(! true)"),
            new TestCase(FormulaType.Keyword, true, "(not false)"),
            new TestCase(FormulaType.Keyword, true, "(! 0)"),
            new TestCase(FormulaType.Keyword, false, "(! 0.01)"),
            // Min
            new TestCase(FormulaType.Float, 2f, "(min 3 2)"),
            new TestCase(FormulaType.Float, 2f, "(minimum 3 2)"),
            new TestCase(FormulaType.Color, Color.blue, "(min #magenta #cyan)"),
            new TestCase(FormulaType.Vector, new Vector4(0, 0, 1, 0), "(min #v_xzw #v_yz)"),
            new TestCase(FormulaType.Vector, new Vector4(0.4f, 0, 0, 0), "(min #v_x 0.4)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0.4f, 0.4f), "(min #blue 0.4)"),
            // Max
            new TestCase(FormulaType.Float, 3f, "(max 3 2)"),
            new TestCase(FormulaType.Float, 3f, "(maximum 3 2)"),
            new TestCase(FormulaType.Color, Color.white, "(max #magenta #cyan)"),
            new TestCase(FormulaType.Vector, Vector4.one, "(max #v_xzw #v_yz)"),
            new TestCase(FormulaType.Vector, new Vector4(1, 0.6f, 0.6f, 0.6f), "(max #v_x 0.6)"),
            new TestCase(FormulaType.Color, new Color(0.6f, 0.6f, 1, 1), "(max #blue 0.6)"),
            // Clamp
            new TestCase(FormulaType.Float, 2f, "(clamp 1 2 4)"),
            new TestCase(FormulaType.Float, 4f, "(clamp 5 2 4)"),
            new TestCase(FormulaType.Color, new Color(0.6f, 0.6f, 0.6f, 0.6f), "(clamp #white (* #white 0.4) (* #white 0.6))"),
            new TestCase(FormulaType.Color, new Color(0.6f, 0.4f, 0.4f, 0.6f), "(clamp #red (* #white 0.4) (* #white 0.6))"),
            new TestCase(FormulaType.Color, new Color(0.4f, 0.4f, 0.4f, 0.4f), "(clamp #clear (* #white 0.4) (* #white 0.6))"),
            new TestCase(FormulaType.Vector, new Vector4(0.6f, 0.6f, 0.6f, 0.6f), "(clamp #v_xyzw (* #v_xyzw 0.4) (* #v_xyzw 0.6))"),
            new TestCase(FormulaType.Vector, new Vector4(0.6f, 0.4f, 0.4f, 0.6f), "(clamp #v_xw (* #v_xyzw 0.4) (* #v_xyzw 0.6))"),
            new TestCase(FormulaType.Vector, new Vector4(0.4f, 0.4f, 0.4f, 0.4f), "(clamp #v_zero (* #v_xyzw 0.4) (* #v_xyzw 0.6))"),
            // Floor 
            new TestCase(FormulaType.Float, 5f, "(fl 5.6)"),
            new TestCase(FormulaType.Float, 7f, "(floor 7.2)"),
            new TestCase(FormulaType.Float, -2f, "(floor -1.5)"),
            // Ceiling
            new TestCase(FormulaType.Float, 6f, "(cl 5.6)"),
            new TestCase(FormulaType.Float, 8f, "(ceil 7.2)"),
            new TestCase(FormulaType.Float, 1f, "(ceiling 0.1)"),
            new TestCase(FormulaType.Float, -1f, "(ceil -1.5)"),
            // Round
            new TestCase(FormulaType.Float, 6f, "(round 5.647)"),
            new TestCase(FormulaType.Float, 5.6f, "(round 5.647 1)"),
            // Power
            new TestCase(FormulaType.Float, 7.3890560989306502f, "(^ 2)"),
            new TestCase(FormulaType.Float, 7.3890560989306502f, "(pow 2)"),
            new TestCase(FormulaType.Float, 20.085536923187667f, "(power 3)"),
            new TestCase(FormulaType.Float, 8f, "(pow 2 3)"),
            new TestCase(FormulaType.Vector, new Vector4(8, 0, 0, 0), "(pow (* #v_x 2) 3)"),
            new TestCase(FormulaType.Color, new Color(8, 0, 0, 8), "(pow (* #red 2) 3)"),
            // Logarithm
            new TestCase(FormulaType.Float, 1.0986122886681098f, "(log 3)"),
            new TestCase(FormulaType.Float, 2.0794415416798357f, "(logarithm 8)"),
            new TestCase(FormulaType.Float, 3f, "(log 8 2)"),
            new TestCase(FormulaType.Vector, new Vector4(2, 2, 2, 2), "(log (* #v_1 9) 3)"),
            new TestCase(FormulaType.Color, new Color(3, 3, 3, 3), "(log (* #white 8) 2)"),
            // Root
            new TestCase(FormulaType.Float, 2f, "(r 4)"),
            new TestCase(FormulaType.Float, 3f, "(root 9)"),
            new TestCase(FormulaType.Float, 4f, "(sqrt 16)"),
            new TestCase(FormulaType.Float, 2f, "(r 8 3)"),
            new TestCase(FormulaType.Color, new Color(3, 3, 3, 3), "(r (* #white 9) 2)"),
            new TestCase(FormulaType.Vector, new Vector4(2, 2, 2, 2), "(r (* #v_1 4) 2)"),
            // Abs
            new TestCase(FormulaType.Float, 3f, "(abs -3)"),
            new TestCase(FormulaType.Float, 5f, "(absolute -5)"),
            new TestCase(FormulaType.Float, 4.57f, "(abs 4.57)"),
            new TestCase(FormulaType.Color, new Color(2, 2, 2, 2), "(abs (* #white -2))"),
            new TestCase(FormulaType.Vector, new Vector4(3, 3, 3, 3), "(abs (* #v_1 -3))"),
            // Modulo
            new TestCase(FormulaType.Float, 1f, "(mod 5 2)"),
            new TestCase(FormulaType.Float, 1.1f, "(mod 5.7 2.3)"),
            new TestCase(FormulaType.Float, 3f, "(modulo 7 4)"),
            new TestCase(FormulaType.Float, 0f, "(rem 9 3)"),
            new TestCase(FormulaType.Float, 4f, "(remainder 10 6)"),
            new TestCase(FormulaType.Float, 2f, "(% 7 5)"),
            // Num
            new TestCase(FormulaType.Float, 5.67f, "(f 5.67)"),
            new TestCase(FormulaType.Float, 5.67f, "(float 5.67)"),
            new TestCase(FormulaType.Float, 5.67f, "(n 5.67)"),
            new TestCase(FormulaType.Float, 5.67f, "(num 5.67)"),
            new TestCase(FormulaType.Float, 5.67f, "(number 5.67)"),
            new TestCase(FormulaType.Float, 1f, "(f true)"),
            new TestCase(FormulaType.Color, new Color(0.5f, 0.5f, 0.5f, 0.5f), "(* #white (f _Num))"),
            // Col - without sub-functions
            new TestCase(FormulaType.Color, Color.white, "(c #white)"),
            new TestCase(FormulaType.Color, Color.white, "(col #white)"),
            new TestCase(FormulaType.Color, Color.white, "(color #white)"),
            new TestCase(FormulaType.Color, Color.white, "(c 1)"),
            new TestCase(FormulaType.Color, Color.cyan, "(c #v_yzw)"),
            new TestCase(FormulaType.Texture, Tex(0.25f, 0.5f, 0.75f, 1), "(* #t_white (c _Col))"),
            new TestCase(FormulaType.Color, new Color(0.5f, 0.5f, 0.5f, 1), "(c 0.5 1)"),
            new TestCase(FormulaType.Color, Color.magenta, "(c 1 0 1)"),
            new TestCase(FormulaType.Color, Color.red, "(c 1 0 0 1)"),
            // Vec
            new TestCase(FormulaType.Vector, Vector4.one, "(v #v_1)"),
            new TestCase(FormulaType.Vector, Vector4.one, "(vec #v_1)"),
            new TestCase(FormulaType.Vector, Vector4.one, "(vector #v_1)"),
            new TestCase(FormulaType.Vector, Vector4.one, "(v 1)"),
            new TestCase(FormulaType.Vector, new Vector4(1, 1, 0, 1), "(v #yellow)"),
            new TestCase(FormulaType.Texture, Tex(0.1f, 0.4f, 0.9f, 1), "(* #t_white (c (v _Vec)))"),
            new TestCase(FormulaType.Vector, new Vector4(1, 0, 0, 1), "(v 1 0 0 1)"),
            // Tex
            new TestCase(FormulaType.Texture, Tex(0.5f, 0.5f, 0.5f, 1), "(t 0.5)"),
            new TestCase(FormulaType.Texture, Tex(0.5f, 0.5f, 0.5f, 0.6f), "(t 0.5 0.6)"),
            new TestCase(FormulaType.Texture, Tex(0.7f, 0.7f, 0.7f, 1), "(tex 0.7)"),
            new TestCase(FormulaType.Texture, Tex(0.2f, 0.2f, 0.2f, 1), "(texture 0.2)"),
            new TestCase(FormulaType.Texture, texes["red"], "(t #red)"),
            new TestCase(FormulaType.Texture, texes["cyan"], "(t #t_cyan)"),
            new TestCase(FormulaType.Texture, texes["red"], "(t _Tex)"),
            new TestCase(FormulaType.Texture, Tex(0.3f, 0.6f, 0.1f, 1), "(t 0.3 0.6 0.1)"),
            new TestCase(FormulaType.Texture, texes["white"], "(t (.g #t_yellow))"),
            new TestCase(FormulaType.Texture, texes["white"], "(t #red #green #blue)"),
            new TestCase(FormulaType.Texture, texes["black"], "(t #v_y #v_z #v_x)"),
            new TestCase(FormulaType.Texture, texes["black"], "(t #t_cyan #t_magenta #t_yellow)"),
            new TestCase(FormulaType.Texture, Tex(0.1f, 0.7f, 0.3f, 0.8f), "(t 0.1 0.7 0.3 0.8)"),
            new TestCase(FormulaType.Texture, texes["green"], "(t #cyan #white #red #black)"),
            new TestCase(FormulaType.Texture, texes["blue"], "(t #v_y #v_x #v_z #v_1)"),
            new TestCase(FormulaType.Texture, texes["clear"], "(t #t_cyan #t_magenta #t_yellow #t_clear)"),
            new TestCase(FormulaType.Texture, texes["black"], "(t 0 #blue #v_xy)"),
            new TestCase(FormulaType.Texture, texes["clear"], "(t #t_clear #blue #v_xy 0)"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0, 0, 0.7f), "(t (* (.a #t_yellow) 0.4) 0 0 (.b (* #t_blue 0.7)))"),
            // Bool
            new TestCase(FormulaType.Keyword, true, "(b true)"),
            new TestCase(FormulaType.Keyword, true, "(bool true)"),
            new TestCase(FormulaType.Keyword, true, "(boolean true)"),
            new TestCase(FormulaType.Keyword, true, "(b 5.34)"),
            new TestCase(FormulaType.Keyword, false, "(b 0)"),
            new TestCase(FormulaType.Keyword, true, "(b 0.000015)"),
            new TestCase(FormulaType.Keyword, false, "(b 0.000001)"),
            new TestCase(FormulaType.Float, 2f, "(* 2 (f (b _KW)))"),
            // Dot
            new TestCase(FormulaType.Float, 1f, "(.x #v_xyzw)"),
            new TestCase(FormulaType.Float, 1f, "(.y #v_xyzw)"),
            new TestCase(FormulaType.Float, 1f, "(.z #v_xyzw)"),
            new TestCase(FormulaType.Float, 1f, "(.w #v_xyzw)"),
            new TestCase(FormulaType.Float, 1f, "(.r #white)"),
            new TestCase(FormulaType.Float, 1f, "(.g #white)"),
            new TestCase(FormulaType.Float, 1f, "(.b #white)"),
            new TestCase(FormulaType.Float, 1f, "(.a #white)"),
            new TestCase(FormulaType.Vector, new Vector4(0.5f, 1, 1, 1), "(.x #v_xyzw 0.5)"),
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 1), "(.b #white 0)"),
            new TestCase(FormulaType.Texture, texes["white"], "(.g #t_magenta 1)"),
            // Col subfunctions
            // Col - mix
            new TestCase(FormulaType.Color, new Color(0.5f, 0, 0.5f, 1), "(c.% #red #blue)"),
            new TestCase(FormulaType.Color, new Color(0.3f, 0, 0.7f, 1), "(c.% #red #blue 0.7)"),
            new TestCase(FormulaType.Color, new Color(0.3f, 0, 0.7f, 1), "(c.mix #red #blue 0.7)"),
            new TestCase(FormulaType.Color, new Color(0.3f, 0, 0.7f, 1), "(c.average #red #blue 0.7)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0, 0), "(c.mix #clear #black 0.7)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0, 0.7f), "(c.mix_a #clear #black 0.7)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0, 0), "(c.mix #clear (* 2 #black) 0.7)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0, 0), "(c.mix_s #clear (* 2 #black) 0.7)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0, 1.4f), "(c.mix_sa #clear (* 2 #black) 0.7)"),
            new TestCase(FormulaType.Color, new Color(1, 0, 0, 1), "(c.mix #black (* 2 #red) 0.7)"),
            new TestCase(FormulaType.Color, new Color(1.4f, 0, 0, 1), "(c.mix_s #black (* 2 #red) 0.7)"),
            new TestCase(FormulaType.Color, new Color(0.25f, 0.25f, 0.25f, 1), "(c.mix #red #blue #green #black)"),
            // Col - add
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 1), "(c.+ #red #green)"),
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 1), "(c.add #red #green)"),
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 1), "(c.+_s #red #green)"),
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 2), "(c.+_sa #red #green)"),
            new TestCase(FormulaType.Color, new Color(0, 1, 0, 0), "(c.+ #clear #green)"),
            new TestCase(FormulaType.Color, new Color(0, 1, 0, 1), "(c.+_a #clear #green)"),
            new TestCase(FormulaType.Color, new Color(0.5f, 0.5f, 0.5f, 0), "(c.+ #clear 0.5)"),
            // Col - sub
            new TestCase(FormulaType.Color, Color.red, "(c.- #yellow #green)"),
            new TestCase(FormulaType.Color, Color.red, "(c.sub #yellow #green)"),
            new TestCase(FormulaType.Color, Color.red, "(c.subtract #yellow #green)"),
            new TestCase(FormulaType.Color, new Color(1, 0, 0, 0), "(c.-_a #yellow #green)"),
            new TestCase(FormulaType.Color, new Color(0, 0, 0, 1), "(c.- #cyan 1.5)"),
            new TestCase(FormulaType.Color, new Color(-1.5f, -0.5f, -0.5f, 1), "(c.-_s #cyan 1.5)"),
            new TestCase(FormulaType.Color, new Color(-1.5f, -0.5f, -0.5f, -0.5f), "(c.-_sa #cyan 1.5)"),
            // Col - mult
            new TestCase(FormulaType.Color, Color.green, "(c.* #yellow #green)"),
            new TestCase(FormulaType.Color, Color.green, "(c.mul #yellow #green)"),
            new TestCase(FormulaType.Color, Color.green, "(c.mult #yellow #green)"),
            new TestCase(FormulaType.Color, Color.green, "(c.multiply #yellow #green)"),
            new TestCase(FormulaType.Color, Color.black, "(c.multiply #yellow #clear)"),
            new TestCase(FormulaType.Color, Color.clear, "(c.multiply_a #yellow #clear)"),
            new TestCase(FormulaType.Color, new Color(1, 1, 0, 1), "(c.multiply #yellow 2)"),
            new TestCase(FormulaType.Color, new Color(2, 2, 0, 1), "(c.multiply_s #yellow 2)"),
            new TestCase(FormulaType.Color, new Color(2, 2, 0, 2), "(c.multiply_sa #yellow 2)"),
            // If
            new TestCase(FormulaType.Float, 1f, "(? true 1 0)"),
            new TestCase(FormulaType.Float, 1f, "(if true 1 0)"),
            new TestCase(FormulaType.Float, 0f, "(if false 1 0)"),
            new TestCase(FormulaType.Float, 0f, "(if 0.000001 1 0)"),
            new TestCase(FormulaType.Float, 1f, "(if 0.000015 1 0)"),
            // Equal
            new TestCase(FormulaType.Keyword, true, "(= 1 1)"),
            new TestCase(FormulaType.Keyword, true, "(eq 1 1)"),
            new TestCase(FormulaType.Keyword, true, "(equals 1 1)"),
            new TestCase(FormulaType.Keyword, true, "(= #white (c 1 1 1 1))"),
            new TestCase(FormulaType.Keyword, true, "(= #v_1 (v 1 1 1 1))"),
            new TestCase(FormulaType.Keyword, true, "(= true true)"),
            new TestCase(FormulaType.Keyword, true, "(= false false)"),
            new TestCase(FormulaType.Keyword, false, "(= 1 2)"),
            new TestCase(FormulaType.Keyword, false, "(= #red #blue)"),
            new TestCase(FormulaType.Keyword, false, "(= #v_xy #v_yz)"),
            new TestCase(FormulaType.Keyword, false, "(= true false)"),
            new TestCase(FormulaType.Keyword, false, "(= #v_1 #white)"),
            // NotEqual
            new TestCase(FormulaType.Keyword, true, "(!= 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(neq 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(notequals 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(!= #white (c 1 1 1 0))"),
            new TestCase(FormulaType.Keyword, true, "(!= #v_1 (v 1 1 0 1))"),
            new TestCase(FormulaType.Keyword, true, "(!= true false)"),
            new TestCase(FormulaType.Keyword, false, "(!= 1 1)"),
            new TestCase(FormulaType.Keyword, false, "(!= #red #red)"),
            new TestCase(FormulaType.Keyword, false, "(!= #v_xy (v 1 1 0 0))"),
            new TestCase(FormulaType.Keyword, false, "(!= true true)"),
            new TestCase(FormulaType.Keyword, true, "(!= #v_1 #white)"),
            // LT
            new TestCase(FormulaType.Keyword, true, "(< 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(lt 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(less 1 2)"),
            new TestCase(FormulaType.Keyword, false, "(< 1 1)"),
            new TestCase(FormulaType.Keyword, false, "(< 1 0)"),
            // GT
            new TestCase(FormulaType.Keyword, true, "(> 2 1)"),
            new TestCase(FormulaType.Keyword, true, "(gt 2 1)"),
            new TestCase(FormulaType.Keyword, true, "(more 2 1)"),
            new TestCase(FormulaType.Keyword, false, "(> 1 1)"),
            new TestCase(FormulaType.Keyword, false, "(> 1 2)"),
            // LE
            new TestCase(FormulaType.Keyword, true, "(<= 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(le 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(lesseq 1 2)"),
            new TestCase(FormulaType.Keyword, true, "(<= 1 1)"),
            new TestCase(FormulaType.Keyword, false, "(<= 1 0)"),
            // GE
            new TestCase(FormulaType.Keyword, true, "(>= 2 1)"),
            new TestCase(FormulaType.Keyword, true, "(ge 2 1)"),
            new TestCase(FormulaType.Keyword, true, "(moreeq 2 1)"),
            new TestCase(FormulaType.Keyword, true, "(>= 1 1)"),
            new TestCase(FormulaType.Keyword, false, "(>= 1 2)"),
            // Null checks
            new TestCase(FormulaType.Float, null, "null"),
            new TestCase(FormulaType.Float, null, "nil"),
            new TestCase(FormulaType.Float, null, "_NonExist"),
            new TestCase(FormulaType.Color, null, "(+ #red (c null))"),
            new TestCase(FormulaType.Color, null, "(if false #red)"),
            new TestCase(FormulaType.Texture, null, "(if (! _Tex) #t_red)"),
            new TestCase(FormulaType.Keyword, false, "(and null #red #t_white)"),
            new TestCase(FormulaType.Keyword, true, "(or null #red #t_white)"),
            new TestCase(FormulaType.Keyword, true, "(or null #red #t_white)"),
            new TestCase(FormulaType.Keyword, false, "(= null 0)"),
            new TestCase(FormulaType.Keyword, true, "(!= null 0)"),
            new TestCase(FormulaType.Keyword, true, "(= null null)"),
            new TestCase(FormulaType.Keyword, false, "(!= null null)"),
            new TestCase(FormulaType.Keyword, true, "(= null (f _NonExist))"),
            new TestCase(FormulaType.Keyword, false, "(!= null (f _NonExist))"),
            new TestCase(FormulaType.Keyword, true, "(! null)"),
            // TexSwizzle stress test
            new TestCase(FormulaType.Texture, Tex(0.1f, 0.4f, 0.7f, 0.9f), "(t 0.1 0.4 0.7 0.9)"),
            new TestCase(FormulaType.Texture, texes["clear"], "(t #blue #red #green #clear)"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0.6f, 0.3f, 0.7f), "(t (.b (t 0.4)) (.r (t 0.6)) (.a (t 1 0.3)) (.g (t 0.7)))"),
            new TestCase(FormulaType.Texture, Tex(0.4f, 0.6f, 0.3f, 0.7f), "(t (c 0.4) 0.6 (.a (t 1 0.3)) (t 1 0.7))"),
            // TexMath stress test
            new TestCase(FormulaType.Texture, Tex(0.1f, 0.4f, 0.7f, 0.9f), "(+ 0 (t 0.1 0.4 0.7 0.9))"),
            new TestCase(FormulaType.Texture, Tex(0.6f, 0.9f, 1.0f, 1.0f), "(+ 0.5 (t 0.1 0.4 0.7 0.9))"),
            new TestCase(FormulaType.Texture, Tex(0.9f, 0.6f, 0.3f, 0.1f), "(- 1 (t 0.1 0.4 0.7 0.9))"),
            new TestCase(FormulaType.Texture, Tex(0.3f, 0.6f, 0.9f, 1.0f), "(+ (t 0.1 0.4 0.7 0.9) 0.2)"),
            new TestCase(FormulaType.Texture, Tex(0.0f, 0.3f, 0.6f, 0.8f), "(- (t 0.1 0.4 0.7 0.9) 0.1)"),
            new TestCase(FormulaType.Texture, Tex(0.75f, 0.63f, 0.87f, 0.95f), "(+ (t 0.1 0.4 0.7 0.9) (c 0.65 0.23 0.17 0.05))"),
            new TestCase(FormulaType.Texture, Tex(0.15f, 0.37f, 0.23f, 0.85f), "(- (t 0.8 0.6 0.4 0.9) (c 0.65 0.23 0.17 0.05))"),
            new TestCase(FormulaType.Texture, Tex(0.05f, 0.2f, 0.35f, 0.45f), "(* 0.5 (t 0.1 0.4 0.7 0.9))"),
            new TestCase(FormulaType.Texture, Tex(0.32f, 0.24f, 0.64f, 0.16f), "(* 0.8 (t 0.4 0.3 0.8 0.2))"),
            new TestCase(FormulaType.Texture, Tex(0.2f, 0.12f, 0.56f, 0.04f), "(* (c 0.5 0.4 0.7 0.2) (t 0.4 0.3 0.8 0.2))"),
        };

        static MigrationTest() {
            Shader testShader = Migration.ShaderAB.LoadAsset<Shader>("vsharper_migration_test.shader");
            if (testShader == null) {
                Log.Message("[VSharper] Could not load test shader, can't run migration tests!");
            } else {
                testMat = new Material(testShader);
                testMat.SetFloat("_Float", 0.75f);
                testMat.SetColor("_Col", new Color(0.25f, 0.5f, 0.75f, 1));
                testMat.SetVector("_Vec", new Vector4(0.1f, 0.4f, 0.9f, 1));
                testMat.SetTexture("_Tex", texes["red"]);
                testMat.SetTextureScale("_Tex", new Vector2(1, 0.5f));
                testMat.SetTextureOffset("_Tex", new Vector2(0.25f, 0.75f));
                testMat.EnableKeyword("_KW");
            }
        }

        private static Texture2D Tex(float r, float g, float b, float a) {
            return Create(1).BackgroundColor(new Color(r, g, b, a)).ToTexture2D();
        }

        public static void Test() {
            if (testMat == null)
                return;
            Log.Info("Starting migration self-test!");

            int success = 0;
            int error = 0;
            foreach (var test in tests) {
                try {
                    var formula = new MigrationFormula("", test.Type, test.Formula);
                    object res = formula.Evaluate(testMat);
                    // Log.Debug($"Testing '{test.Formula}' ({test.Type}), got: {res}");
                    if (test.Expect == null && res != null) {
                        Log.Warning($"{test.Type} test failed! Expected null, got '{res}' from formula: {test.Formula}!");
                    } else if (test.Expect != null && res == null) {
                        Log.Warning($"{test.Type} test failed! Expected '{test.Expect}', got null from formula: {test.Formula}!");
                    } else if (test.Expect == null && res == null) {
                        success++;
                    } else {
                        switch (test.Type) {
                            case FormulaType.Float:
                                if (Mathf.Abs((float)test.Expect - (float)res) >= 1E-05)
                                    Log.Warning($"Float test failed! Expected '{test.Expect}', got '{res}' from formula: {test.Formula}");
                                else success++;
                                break;
                            case FormulaType.Color:
                                if (!((Color)test.Expect).Matches((Color)res))
                                    Log.Warning($"Color test failed! Expected '{test.Expect}', got '{res}' from formula: {test.Formula}");
                                else success++;
                                break;
                            case FormulaType.TexST:
                            case FormulaType.Vector:
                                if (!((Vector4)test.Expect).Matches((Vector4)res))
                                    Log.Warning($"Vector test failed! Expected '{test.Expect}', got '{res}' from formula: {test.Formula}");
                                else success++;
                                break;
                            case FormulaType.Texture:
                                Texture2D texVal = (Texture2D)test.Expect;
                                Texture2D texRes = (Texture2D)(Texture)res;
                                if (!texVal.GetPixel(0, 0).Matches(texRes.GetPixel(0, 0))) {
                                    Color c = texRes.GetPixel(0, 0);
                                    Log.Warning($"Texture test failed! Expected '{texVal.GetPixel(0, 0)}', got '({c.r}, {c.g}, {c.b}, {c.a})' from formula: {test.Formula}");
                                } else success++;
                                break;
                            case FormulaType.Keyword:
                                if ((bool)test.Expect != (bool)res)
                                    Log.Warning($"Bool test failed! Expected '{test.Expect}', got '{res}' from formula: {test.Formula}");
                                else success++;
                                break;
                            default:
                                throw new System.ArgumentException($"Unexpected test type: {test.Type}");
                        }
                    }
                } catch (System.Exception e) {
                    Log.Error($"Test of type {test.Type} errored! Expected '{test.Expect}' from formula: {test.Formula}\nDetails:" + e.ToString());
                    error++;
                }
            }
            Log.Info($"Migration self-test results: {success} successful, {tests.Count - success - error} invalid, {error} errored");
        }

        private struct TestCase {
            public FormulaType Type;
            public object Expect;
            public string Formula;

            public TestCase(FormulaType type, object expect, string formula) {
                Type = type;
                Expect = expect;
                Formula = formula;
            }
        }
    }
}