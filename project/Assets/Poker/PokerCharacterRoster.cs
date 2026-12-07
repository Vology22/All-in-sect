using System;
using UnityEngine;

namespace AllInSect
{
    internal static class PokerCharacterRoster
    {
        private static Character[] characters;

        public static Character[] Characters
        {
            get
            {
                if (characters != null) return characters;
                var source = Resources.Load<TextAsset>("PokerCharacters/Roster");
                characters = JsonUtility.FromJson<Roster>(source.text).characters;
                return characters;
            }
        }

        public static Character Find(string id) => Array.Find(Characters, character => character.id == id);

        [Serializable] internal sealed class Character { public string id, name, model; }
        [Serializable] private sealed class Roster { public Character[] characters; }
    }
}
