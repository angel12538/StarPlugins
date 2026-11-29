Shader "test" {
    Properties {
        _MainTex ("MainTex", 2D) = "white" {}
        
        _Num ("Float", Float) = 0.5
        _Col ("Color", Color) = (0.25, 0.5, 0.75, 1)
        _Vec ("Vector", Vector) = (0.1, 0.4, 0.9, 1)
        _Tex ("Texture", 2D) = "red" {}
    }

    SubShader {
        Pass {
            CGPROGRAM
            #pragma target 5.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _KW
            
            #include "UnityCG.cginc"

            uniform sampler2D _MainTex;
            
            float _Num;
            float4 _Col;
            float4 _Vec;
            uniform sampler2D _Tex;
            float4 _Tex_ST;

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
            #ifdef _KW
                _Num = 3 * _Num;
            #endif
                float4 t = tex2D(_Tex, i.uv0);

                return _Num * t + _Col + _Vec;
            }
            ENDCG
        }
    }
}