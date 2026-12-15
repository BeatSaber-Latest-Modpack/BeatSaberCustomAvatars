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

using BeatSaberMarkupLanguage.Tags;
using HMUI;
using UnityEngine;

namespace CustomAvatar.UI.CustomTags
{
    /// <summary>
    /// The search field of the game's level list. The game shows its keyboard when it's clicked.
    /// </summary>
    internal class SearchInputTag : BSMLTag
    {
        public override string[] Aliases { get; } = ["ca.search-input"];

        public override GameObject CreateObject(Transform parent)
        {
            InputFieldView original = DiContainer.Resolve<LevelSearchViewController>()._searchTextInputFieldView;
            InputFieldView inputField = Object.Instantiate(original, parent, false);
            inputField.name = "SearchInputField";
            inputField.ClearInput();

            return inputField.gameObject;
        }
    }
}
