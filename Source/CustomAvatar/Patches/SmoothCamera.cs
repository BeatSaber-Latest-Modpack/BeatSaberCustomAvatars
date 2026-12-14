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
using HarmonyLib;

namespace CustomAvatar.Patches
{
    /// <summary>
    /// The game copies the main camera's near clip plane and reads whether third person is enabled when it turns on smooth camera, which can be
    /// after <see cref="Rendering.Cameras.SmoothCamera"/> was created.
    /// </summary>
    [HarmonyPatch(typeof(global::SmoothCamera), nameof(global::SmoothCamera.Init))]
    internal static class SmoothCamera
    {
        private static void Postfix(global::SmoothCamera __instance)
        {
            if (__instance.TryGetComponent(out Rendering.Cameras.SmoothCamera smoothCamera))
            {
                smoothCamera.UpdateSmoothCamera();
            }
        }
    }
}
