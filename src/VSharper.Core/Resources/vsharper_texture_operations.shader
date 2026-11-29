Shader "texture_operations" {
    Properties {
        _MainTex ("MainTex", 2D) = "white" {}
        
        _T1 ("Texture 1", 2D) = "clear" {}
        _T2 ("Texture 2", 2D) = "clear" {}
        _T3 ("Texture 3", 2D) = "clear" {}
        _T4 ("Texture 4", 2D) = "clear" {}

        _InC1 ("In Combinator 1", Color) = (1, 0, 0, 0)
        _InC2 ("In Combinator 2", Color) = (0, 1, 0, 0)
        _InC3 ("In Combinator 3", Color) = (0, 0, 1, 0)
        _InC4 ("In Combinator 4", Color) = (0, 0, 0, 1)

        _OutC1 ("Out Combinator 1", Int) = 0
        _OutC2 ("Out Combinator 2", Int) = 1
        _OutC3 ("Out Combinator 3", Int) = 2
        _OutC4 ("Out Combinator 4", Int) = 3

        _OutCol ("Out Color", Color) = (1, 1, 1, 1)

        _MultX ("Multiply multiplicator by", Float) = 1
        _AddX ("Multiply adder by", Float) = 1
    }

    SubShader {
        // Pass 0: Swizzling
        Pass {
            CGPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            uniform sampler2D _MainTex;
            
            uniform sampler2D _T1;
            uniform sampler2D _T2;
            uniform sampler2D _T3;
            uniform sampler2D _T4;

            float4 _InC1;
            float4 _InC2;
            float4 _InC3;
            float4 _InC4;

            int _OutC1;
            int _OutC2;
            int _OutC3;
            int _OutC4;

            float4 _OutCol;
            
            float _MultX;
            float _AddX;

            struct input {
                float4 pos : POSITION;
                float2 uv0 : TEXCOORD0;
            };
            
            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
            };

            v2f vert (input v) {
                v2f o = (v2f)0;
                o.uv0 = v.uv0;
                o.pos = UnityObjectToClipPos(v.pos);
                return o;
            }

            float G2L(float f) {
                f = saturate(f);
                return pow(f, 2.31859 - 5.051915 / (100 * f + 5.637983));
            }

            float L2G(float f) {
                f = saturate(f);
                float base = 2.270558 - 0.9469868 / (100 * f + 2.574961);
                float correction = 0.0046 + (sin(sqrt(105 * f + 0.01) - 0.15) - 0.86538) / (0.73964 + 721.15 * f);
                return pow(f, 1 / (base + correction));
            }

            float Flatten(float4 t, float4 c) {
                float4 res = t * c;
                return res.r + res.g + res.b + res.a;
            }

            float PlaceAt(float f, float at) {
                return saturate(1 - abs(f - at));
            }

            float Combine(float t1, float t2, float t3, float t4, int c) {
                return t1 * PlaceAt(c, 0)
                    + t2 * PlaceAt(c, 1)
                    + t3 * PlaceAt(c, 2)
                    + t4 * PlaceAt(c, 3);
            }

            float4 frag(v2f i) : COLOR {
                float t1 = Flatten(tex2D(_T1, i.uv0), _InC1);
                t1 = lerp(t1, G2L(t1), any(_InC1.w));
                float t2 = Flatten(tex2D(_T2, i.uv0), _InC2);
                t2 = lerp(t2, G2L(t2), any(_InC2.w));
                float t3 = Flatten(tex2D(_T3, i.uv0), _InC3);
                t3 = lerp(t3, G2L(t3), any(_InC3.w));
                float t4 = Flatten(tex2D(_T4, i.uv0), _InC4);
                t4 = lerp(L2G(t4), t4, any(_InC4.w));

                float4 res = float4(
                    Combine(t1, t2, t3, t4, _OutC1),
                    Combine(t1, t2, t3, t4, _OutC2),
                    Combine(t1, t2, t3, t4, _OutC3),
                    Combine(t1, t2, t3, t4, _OutC4)
                );

                return res * _OutCol;
            }
            ENDCG
        }

        // Pass 1: Addition / multiplication
        Pass {
            CGPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _SUB
            #include "UnityCG.cginc"

            uniform sampler2D _MainTex;
            
            uniform sampler2D _T1;
            uniform sampler2D _T2;
            uniform sampler2D _T3;
            uniform sampler2D _T4;

            float4 _InC1;
            float4 _InC2;
            float4 _InC3;
            float4 _InC4;

            int _OutC1;
            int _OutC2;
            int _OutC3;
            int _OutC4;

            float4 _OutCol;

            struct input {
                float4 pos : POSITION;
                float2 uv0 : TEXCOORD0;
            };
            
            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
            };

            v2f vert (input v) {
                v2f o = (v2f)0;
                o.uv0 = v.uv0;
                o.pos = UnityObjectToClipPos(v.pos);
                return o;
            }

            float G2L(float f) {
                f = saturate(f);
                return pow(f, 2.31859 - 5.051915 / (100 * f + 5.637983));
            }

            float L2G(float f) {
                f = saturate(f);
                return pow(f, 1 / (2.270558 - 0.9469868 / (100 * f + 2.574961)));
            }

            float4 Correct(float4 f) {
                return float4(L2G(f.r), L2G(f.g), L2G(f.b), f.a);
            }

            float4 frag(v2f i) : COLOR {
                float AddX = 1;
                float4 t1 = Correct(tex2D(_T1, i.uv0));
                float4 t2 = Correct(tex2D(_T2, i.uv0));
                float4 t3 = Correct(tex2D(_T3, i.uv0));
            #ifdef _SUB
                AddX = -1;
            #endif
                
                return (t1 * (t2 * _InC1)) + (t3 * AddX) + (_OutCol * AddX);
            }
            ENDCG
        }

        // Pass 2: Flip for WebP encoding
        Pass {
            CGPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            uniform sampler2D _MainTex;

            struct input {
                float4 pos : POSITION;
                float2 uv0 : TEXCOORD0;
            };
            
            struct v2f {
                float4 pos : SV_POSITION;
                float2 uv0 : TEXCOORD0;
            };

            v2f vert (input v) {
                v2f o = (v2f)0;
                o.uv0 = v.uv0;
                o.pos = UnityObjectToClipPos(v.pos);
                return o;
            }

            float4 frag(v2f i) : COLOR {
                float2 uv = float2(i.uv0.x, 1 - i.uv0.y);
                return tex2D(_MainTex, uv);
            }
            ENDCG
        }
    }
}