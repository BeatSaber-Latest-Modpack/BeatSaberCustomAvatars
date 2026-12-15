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

using HMUI;
using UnityEngine;
using Zenject;

namespace CustomAvatar.Player
{
    /// <summary>
    /// Raises the menu's screens along with the floor, since they almost touch it. They stay in place when the floor is lowered.
    /// </summary>
    internal class MenuScreensManager : ILateTickable
    {
        private readonly PlayerAvatarManager _playerAvatarManager;
        private readonly Transform _transform;

        private float _originalY;
        private float _currentY;

        protected MenuScreensManager(PlayerAvatarManager playerAvatarManager, HierarchyManager hierarchyManager)
        {
            _playerAvatarManager = playerAvatarManager;
            _transform = hierarchyManager.transform;
            _originalY = _currentY = _transform.localPosition.y;
        }

        public void LateTick()
        {
            Vector3 position = _transform.localPosition;

            // the game (multiplayer lobby) and other mods (SmallMenu) also move the screens, without knowing about the floor
            if (position.y != _currentY)
            {
                _originalY = position.y;
            }

            float y = _originalY + Mathf.Max(0, _playerAvatarManager.GetFloorOffset());

            if (position.y != y)
            {
                position.y = y;
                _transform.localPosition = position;
            }

            // read it back since the position can be rounded
            _currentY = _transform.localPosition.y;
        }
    }
}
