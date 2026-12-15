using UnityEditor;
using UnityEngine;

namespace EnergyCharge.EditorTools
{
    /// <summary>
    /// カードイラスト（白シルエット＋アルファ、RawImage で着色）の取り込み設定（v0.5 レビュー合意）:
    /// ミップマップ有り（縮小表示のちらつき防止）・Trilinear・Clamp・最大 256・Standalone は BC7（縁の階調を保つ）・Crunch なし。
    /// </summary>
    public sealed class CardArtPostprocessor : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/CardArt/")) return;
            var ti = (TextureImporter)assetImporter;
            ti.textureType = TextureImporterType.Default;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.maxTextureSize = 256;
            ti.crunchedCompression = false;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            var st = ti.GetPlatformTextureSettings("Standalone");
            st.overridden = true;
            st.maxTextureSize = 256;
            st.format = TextureImporterFormat.BC7;
            st.crunchedCompression = false;
            ti.SetPlatformTextureSettings(st);
        }
    }
}
