using static VSharper.Features.Migration;
using UnityEngine;
using WebP;
using KKAPI.Utilities;
using System;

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
                    return RenderTo2D(rt).EncodeToWebP(quality, out _);
                } finally {
                    GL.sRGBWrite = sRGB;
                    RenderTexture.ReleaseTemporary(rt);
                }
            } else {
                return tex.EncodeToWebP(quality, out _);
            }
        } catch (DllNotFoundException ex) {
            if (ex.Message.ToLower().Contains("webp")) {
                Log.Message("[VSharper] libwebp.lib not found! Please make sure it's in the same folder as the MaterialEditor .dll!");
            }
            return null;
        }
    }
}