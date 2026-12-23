using System.Collections.Generic;
using UnityEngine;

namespace SalsuPrototype
{
    // URP와 Built-in 양쪽에서 동작하는 단색 머티리얼 생성기.
    // 같은 색은 캐시해서 재사용하므로 드로우콜과 메모리를 아낀다.
    public static class LowPolyMaterials
    {
        static readonly Dictionary<int, Material> cache = new Dictionary<int, Material>();
        static readonly Dictionary<uint, Material> unlitCache = new Dictionary<uint, Material>();
        static Shader litShader;

        static Shader LitShader
        {
            get
            {
                if (litShader != null) return litShader;
                // 빌드에 넣을 때는 Project Settings > Graphics > Always Included Shaders에
                // 아래 셰이더를 추가하거나, 직접 만든 머티리얼로 교체하세요.
                litShader = Shader.Find("Universal Render Pipeline/Simple Lit");
                if (litShader == null) litShader = Shader.Find("Universal Render Pipeline/Lit");
                if (litShader == null) litShader = Shader.Find("Standard");
                return litShader;
            }
        }

        static bool IsUrp(Material m) => m.shader.name.StartsWith("Universal");

        public static Material Get(Color32 color)
        {
            int key = (color.r << 24) | (color.g << 16) | (color.b << 8) | color.a;
            if (cache.TryGetValue(key, out var mat) && mat != null) return mat;

            mat = new Material(LitShader) { name = "LowPoly_" + ColorUtility.ToHtmlStringRGB(color) };
            SetColor(mat, color);
            if (IsUrp(mat))
            {
                mat.SetFloat("_Smoothness", 0.05f);
            }
            else
            {
                mat.SetFloat("_Glossiness", 0.05f);
            }
            cache[key] = mat;
            return mat;
        }

        public static Material Get(uint hex) => Get(Hex(hex));

        // 빛의 영향을 받지 않는 단색 (체력바 같은 월드 UI). 이것도 같은 색은 다시 쓴다.
        public static Material GetUnlit(uint hex)
        {
            if (unlitCache.TryGetValue(hex, out var mat) && mat != null) return mat;
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            mat = new Material(shader) { name = "LowPolyUnlit_" + hex.ToString("X6") };
            SetColor(mat, Hex(hex));
            unlitCache[hex] = mat;
            return mat;
        }

        public static Material GetTransparent(uint hex, float alpha)
        {
            var c = Hex(hex);
            var mat = new Material(LitShader) { name = "LowPolyWater_" + hex.ToString("X6") };
            SetColor(mat, new Color(c.r / 255f, c.g / 255f, c.b / 255f, alpha));

            if (IsUrp(mat))
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetFloat("_Smoothness", 0.6f);
            }
            else
            {
                mat.SetFloat("_Mode", 3f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.SetFloat("_Glossiness", 0.6f);
            }
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return mat;
        }

        static void SetColor(Material mat, Color color)
        {
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        }

        public static Color32 Hex(uint hex) =>
            new Color32((byte)((hex >> 16) & 0xFF), (byte)((hex >> 8) & 0xFF), (byte)(hex & 0xFF), 255);
    }
}
