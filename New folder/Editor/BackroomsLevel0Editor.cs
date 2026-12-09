#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BackroomsLevel0))]
public class BackroomsLevel0Editor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space(10);
        var generator = (BackroomsLevel0)target;
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Generate Level In Editor", GUILayout.Height(32)))
            {
                Undo.RegisterFullObjectHierarchyUndo(generator.gameObject, "Generate Backrooms Level 0");
                generator.Generate();
                EditorUtility.SetDirty(generator);
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("Clear Generated", GUILayout.Height(32)))
            {
                Undo.RegisterFullObjectHierarchyUndo(generator.gameObject, "Clear Backrooms Level 0");
                for (int i = generator.transform.childCount - 1; i >= 0; i--)
                    Undo.DestroyObjectImmediate(generator.transform.GetChild(i).gameObject);
                EditorUtility.SetDirty(generator);
                SceneView.RepaintAll();
            }
        }
        EditorGUILayout.HelpBox("Generate before Play, then save the scene. Keep Generate On Start disabled to avoid rebuilding the level at runtime.", MessageType.Info);
    }
}
#endif
