using static VSharper.Features.Migration;
using KKAPI.Utilities;
using UnityEngine;
using System;
using WebP;

internal static class Extensions {
    private static readonly bool webpEncodeFlips = false;
    static Extensions() {
        try {
            Texture2D tex = new Texture2D(1, 2);
            tex.SetPixel(0, 0, Color.black);
            tex.SetPixel(0, 1, Color.white);
            tex.Apply();

            Texture2D tex2 = new Texture2D(1, 2);
            tex2.LoadWebP(tex.EncodeToWebP(-1, out _), out _);
            tex2 = tex2.ToTexture2D();
            webpEncodeFlips = tex2.GetPixel(0, 0) == Color.white;
        } catch (DllNotFoundException ex) {
            if (ex.Message.ToLower().Contains("webp")) {
                Log.Message("[VSharper] libwebp.lib not found! Please make sure it's in the same folder as the MaterialEditor .dll!");
            }
        }
    }
    
    public static string NameFormatted(this Material go) => go == null ? "" : go.name.Replace("(Instance)", "").Replace(" Instance", "").Trim();
    public static string NameFormatted(this Renderer go) => go == null ? "" : go.name.Replace("(Instance)", "").Replace(" Instance", "").Trim();
    public static string NameFormatted(this Shader go) => go == null ? "" : go.name.Replace("(Instance)", "").Replace(" Instance", "").Trim();
    
    public static KK_Plugins.MaterialEditor.MaterialEditorCharaController GetController(this ChaControl chaControl) {
        if (chaControl == null || chaControl.gameObject == null)
            return null;
        return chaControl.gameObject.GetComponent<KK_Plugins.MaterialEditor.MaterialEditorCharaController>();
    }
    
    internal static byte[] ToWebP(this Texture2D tex, float quality = -1) {
        try {
            if (webpEncodeFlips) {
                Material mat = new Material(MigrationFormula.Method.texOpShader);

                bool sRGB = GL.sRGBWrite;
                RenderTexture rt = RenderTexture.GetTemporary(tex.width, tex.height, 0, RenderTextureFormat.ARGB32);
                try {
                    GL.sRGBWrite = true;
                    Graphics.Blit(tex, rt, mat, 2); // Pre-flipping
                    return To2D(rt).EncodeToWebP(quality, out _);
                } finally {
                    GL.sRGBWrite = sRGB;
                    RenderTexture.ReleaseTemporary(rt);
                }
            } else {
                return tex.GetReadable().EncodeToWebP(quality, out _);
            }
        } catch (DllNotFoundException ex) {
            if (ex.Message.ToLower().Contains("webp")) {
                Log.Message("[VSharper] libwebp.lib not found! Please make sure it's in the same folder as the MaterialEditor .dll!");
            }
            return null;
        }
    }

    internal static Texture2D To2D(this RenderTexture rt) {
        var prev = RenderTexture.active;
        try {
            RenderTexture.active = rt;
            var readable = new Texture2D(rt.width, rt.height, TextureFormat.ARGB32, true) {
                anisoLevel = rt.anisoLevel,
                filterMode = rt.filterMode,
                wrapMode = rt.wrapMode
            };
            readable.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            readable.Apply(true);
            return readable;
        } finally {
            RenderTexture.active = prev;
        }
    }

    internal static Texture2D GetReadable(this Texture tex) {
        if (!tex) return null;
        if (tex.width <= 0 || tex.height <= 0) return new Texture2D(0, 0);

        if (IsReadable()) {
            if (tex is Texture2D tex2D) {
                return tex2D;
            } else if (tex is RenderTexture texRT) {
                return texRT.To2D();
            }
            throw new ArgumentException($"Unsupported Texture type: {tex.GetType()}");
        } else {
            var rt = RenderTexture.GetTemporary(tex.width, tex.height, 0,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            try {
                GL.Clear(true, true, Color.clear);
                Graphics.Blit(tex, rt);
                return rt.To2D();
            } finally {
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        bool IsReadable() {
            try {
                if (tex is Texture2D t2d)
                    t2d.GetPixel(0, 0);
                return true;
            } catch (UnityException) {
                return false;
            }
        }
    }
}