//  Beat Saber Custom Avatars - Custom player models for body presence in Beat Saber.
//  Copyright © 2018-2026  Nicolas Gnyra and Beat Saber Custom Avatars Contributors
//
//  This library is free software: you can redistribute it and/or
//  modify it under the terms of the GNU Lesser General Public
//  License as published by the Free Software Foundation, either
//  version 3 of the License, or (at your option) any later version.
//
//  This program is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
//  GNU Lesser General Public License for more details.
//
//  You should have received a copy of the GNU Lesser General Public License
//  along with this program.  If not, see <https://www.gnu.org/licenses/>.

using System.Collections.Generic;
using CustomAvatar.Logging;
using CustomAvatar.Utilities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CustomAvatar.Rendering
{
    /// <summary>
    /// Avatars are built with old Unity versions, so the shaders inside them often don't work on Beat Saber's Unity 6/URP
    /// renderer (missing single-pass instanced variants, built-in pipeline only passes, GrabPass). Materials using one of
    /// the avatar SDK shaders get the copy rebuilt with Unity 6 that ships with the mod (matched by shader name, properties
    /// carry over by name). Materials whose shader has no pass URP draws get a simple fallback shader instead of being invisible.
    /// </summary>
    internal class AvatarShaderReplacer
    {
        // Passes URP draws in Beat Saber; untagged passes are drawn as SRPDefaultUnlit
        private static readonly HashSet<string> kDrawnLightModes = ["", "SRPDefaultUnlit", "UniversalForward", "UniversalForwardOnly"];

        // These used GrabPass, which now samples the URP Opaque Texture instead
        private static readonly HashSet<string> kShadersUsingOpaqueTexture = ["BeatSaber/Standard", "BeatSaber/StandardAlpha(cookie)"];

        // BeatSaber/Uber only uses it in its "Grabpass" rendering mode
        private const string kUberShaderName = "BeatSaber/Uber";
        private const string kUberGrabPassKeyword = "_GRABPASS_ON";

        private static readonly ShaderTagId kLightModeTagId = new("LightMode");
        private static readonly int kEmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int kMainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int kTexId = Shader.PropertyToID("_Tex");

        private readonly ILogger<AvatarShaderReplacer> _logger;
        private readonly AssetLoader _assetLoader;

        protected AvatarShaderReplacer(ILogger<AvatarShaderReplacer> logger, AssetLoader assetLoader)
        {
            _logger = logger;
            _assetLoader = assetLoader;
        }

        internal void ReplaceShaders(GameObject root)
        {
            HashSet<Material> materials = [];

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material != null)
                    {
                        materials.Add(material);
                    }
                }

                if (renderer is ParticleSystemRenderer particleSystemRenderer && particleSystemRenderer.trailMaterial != null)
                {
                    materials.Add(particleSystemRenderer.trailMaterial);
                }
            }

            int replaced = 0;
            List<string> fallbacks = [];
            bool needsOpaqueTexture = false;

            foreach (Material material in materials)
            {
                Shader shader = material.shader;

                if (shader != null && _assetLoader.avatarShaders.TryGetValue(shader.name, out Shader replacement))
                {
                    SetShader(material, replacement);
                    needsOpaqueTexture |= kShadersUsingOpaqueTexture.Contains(replacement.name) || (replacement.name == kUberShaderName && material.IsKeywordEnabled(kUberGrabPassKeyword));
                    replaced++;
                }
                else if (shader == null || !shader.isSupported || !HasDrawnPass(shader))
                {
                    fallbacks.Add($"'{material.name}' ({(shader != null ? shader.name : "no shader")})");
                    ApplyFallback(material);
                }
            }

            _logger.LogInformation($"Replaced the shader on {replaced} of {materials.Count} material(s) with the Unity 6 avatar SDK shaders");

            if (fallbacks.Count > 0)
            {
                _logger.LogWarning($"{fallbacks.Count} material(s) use a shader that can't be drawn in Beat Saber; using a simple fallback shader for: {string.Join(", ", fallbacks)}");
            }

            if (needsOpaqueTexture)
            {
                EnsureOpaqueTexture();
            }
        }

        private static bool HasDrawnPass(Shader shader)
        {
            for (int i = 0; i < shader.passCount; i++)
            {
                if (kDrawnLightModes.Contains(shader.FindPassTagValue(i, kLightModeTagId).name))
                {
                    return true;
                }
            }

            return false;
        }

        private static void SetShader(Material material, Shader shader)
        {
            // keywords the new shader doesn't declare are dropped, and the render queue would be reset to the shader's
            string[] keywords = material.shaderKeywords;
            int renderQueue = material.renderQueue;

            // some avatar SDK versions of e.g. BeatSaber/Unlit Glow named the texture _MainTex while ours use _Tex
            Texture mainTexture = null;
            Vector2 mainTextureScale = Vector2.one;
            Vector2 mainTextureOffset = Vector2.zero;

            if (material.HasProperty(kMainTexId))
            {
                mainTexture = material.GetTexture(kMainTexId);
                mainTextureScale = material.GetTextureScale(kMainTexId);
                mainTextureOffset = material.GetTextureOffset(kMainTexId);
            }

            material.shader = shader;
            material.shaderKeywords = keywords;
            material.renderQueue = renderQueue;

            if (mainTexture != null && !material.HasProperty(kMainTexId) && material.HasProperty(kTexId) && material.GetTexture(kTexId) == null)
            {
                material.SetTexture(kTexId, mainTexture);
                material.SetTextureScale(kTexId, mainTextureScale);
                material.SetTextureOffset(kTexId, mainTextureOffset);
            }
        }

        private void ApplyFallback(Material material)
        {
            // Unity's Standard shader only uses emission when the keyword is on
            bool emission = material.IsKeywordEnabled("_EMISSION");

            SetShader(material, _assetLoader.legacyFallbackShader);

            if (!emission && material.HasProperty(kEmissionColorId))
            {
                material.SetColor(kEmissionColorId, Color.black);
            }
        }

        private void EnsureOpaqueTexture()
        {
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp)
            {
                _logger.LogWarning("The render pipeline is not URP; BeatSaber/Standard materials won't pick up scene lighting");
                return;
            }

            if (urp.supportsCameraOpaqueTexture)
            {
                return;
            }

            urp.supportsCameraOpaqueTexture = true;
            _logger.LogInformation("Enabled the URP Opaque Texture for BeatSaber/Standard materials");
        }
    }
}
