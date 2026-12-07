using System.Linq;
using UnityEditor;
using UnityEngine;

namespace AllInSect.Editor
{
    [CustomEditor(typeof(MainMenu))]
    internal sealed class MainMenuInspector : UnityEditor.Editor
    {
        private static readonly string[] PageFields =
            { "mainView", "lanView", "authView", "playView", "characterView", "brsView", "settingsView", "rulesView" };

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var pages = PageFields
                .Select(field => serializedObject.FindProperty(field).objectReferenceValue as GameObject)
                .Where(page => page != null)
                .ToArray();

            EditorGUILayout.LabelField("Preview in Scene", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(Application.isPlaying))
            {
                foreach (var page in pages)
                {
                    if (!GUILayout.Button(page.activeSelf ? $"{page.name} • visible" : page.name))
                        continue;

                    Undo.RecordObjects(pages, "Preview menu page");
                    foreach (var other in pages)
                        other.SetActive(other == page);
                }
            }

            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
    }
}
