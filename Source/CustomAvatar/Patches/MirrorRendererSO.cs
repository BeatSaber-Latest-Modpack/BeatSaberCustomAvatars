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

using CustomAvatar.Avatar;
using CustomAvatar.Configuration;
using SiraUtil.Affinity;
using UnityEngine;

namespace CustomAvatar.Patches
{
    internal class MirrorRendererSO : IAffinity
    {
        private readonly Settings _settings;

        protected MirrorRendererSO(Settings settings)
        {
            _settings = settings;
        }

        // Since 1.47.0 mirrors are rendered by a URP render feature (PlanarMirrorRenderPass) instead of a dedicated mirror camera.
        // The layers it draws come from MirrorRendererSO.reflectLayers (masked with the current camera's culling mask).
        [AffinityPatch(typeof(global::MirrorRendererSO), nameof(global::MirrorRendererSO.reflectLayers), AffinityMethodType.Getter)]
        [AffinityPostfix]
        public void ReflectLayers_Postfix(ref LayerMask __result)
        {
            // A mirror with no reflected layers is treated as disabled by the game; don't turn it on.
            if (__result.value == 0)
            {
                return;
            }

            if (_settings.showAvatarInMirrors)
            {
                __result.value |= AvatarLayers.kAllLayersMask;
            }
            else
            {
                __result.value &= ~AvatarLayers.kAllLayersMask;
            }
        }
    }
}
