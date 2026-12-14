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
using System.Reflection;
using System.Reflection.Emit;
using CustomAvatar.Avatar;
using CustomAvatar.Configuration;
using HarmonyLib;
using UnityEngine;

namespace CustomAvatar.Patches
{
    /// <summary>
    /// Since 1.46.0 mirrors are rendered by a URP render feature instead of a dedicated mirror camera. They only reflect layers that are both in
    /// <see cref="global::MirrorRendererSO.reflectLayers"/> and visible to the camera looking at them, so by default whatever is hidden in first
    /// person (the whole avatar or just the head) would be missing from them too.
    /// </summary>
    [HarmonyPatch]
    internal static class MirrorRendererSO
    {
        private static readonly MethodInfo kReflectLayersGetter = AccessTools.PropertyGetter(typeof(global::MirrorRendererSO), nameof(global::MirrorRendererSO.reflectLayers));
        private static readonly MethodInfo kGetReflectLayers = AccessTools.Method(typeof(MirrorRendererSO), nameof(GetReflectLayers));
        private static readonly MethodInfo kCullingMaskGetter = AccessTools.PropertyGetter(typeof(Camera), nameof(Camera.cullingMask));
        private static readonly MethodInfo kGetCullingMask = AccessTools.Method(typeof(MirrorRendererSO), nameof(GetCullingMask));

        internal static Settings settings { get; set; }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(MirrorRendererFeature), nameof(MirrorRendererFeature.AddRenderPasses));
            yield return AccessTools.Method(typeof(PlanarMirrorRenderPass), nameof(PlanarMirrorRenderPass.RecordRenderGraph));
        }

        // The getters' calls are replaced since the JIT can inline them in these methods, which skips patches on the getters themselves
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(kReflectLayersGetter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = kGetReflectLayers;
                }
                else if (instruction.Calls(kCullingMaskGetter))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = kGetCullingMask;
                }

                yield return instruction;
            }
        }

        private static LayerMask GetReflectLayers(global::MirrorRendererSO mirrorRenderer)
        {
            LayerMask layers = mirrorRenderer.reflectLayers;

            // A mirror with no reflected layers is treated as disabled by the game; don't turn it on.
            if (settings == null || layers.value == 0)
            {
                return layers;
            }

            if (settings.showAvatarInMirrors)
            {
                layers.value |= AvatarLayers.kAllLayersMask;
            }
            else
            {
                layers.value &= ~AvatarLayers.kAllLayersMask;
            }

            return layers;
        }

        private static int GetCullingMask(Camera camera)
        {
            int mask = camera.cullingMask;

            // cameras that don't show avatars at all shouldn't show them in mirrors either
            return (mask & AvatarLayers.kAlwaysVisibleMask) != 0 ? mask | AvatarLayers.kOnlyInThirdPersonMask : mask;
        }
    }
}
