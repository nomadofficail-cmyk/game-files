#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class BackroomsMainMenuEditor
{
    // Adds the menu to the currently open scene (overlay mode).
    [MenuItem("GameObject/Backrooms/CRT Main Menu", false, 10)]
    static void AddMenuToScene()
    {
        var go = new GameObject("CRT Main Menu");
        go.AddComponent<BackroomsMainMenu>();
        Undo.RegisterCreatedObjectUndo(go, "Create CRT Main Menu");
        Selection.activeGameObject = go;
    }

    // One click: new MainMenu scene (index 0 in Build Settings) that starts the scene you currently have open.
    [MenuItem("Tools/Backrooms/Create CRT Main Menu Scene")]
    static void CreateMenuScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        string gameScenePath = SceneManager.GetActiveScene().path; // empty if the open scene was never saved

        Directory.CreateDirectory("Assets/Scenes");
        string menuPath = AssetDatabase.GenerateUniqueAssetPath("Assets/Scenes/MainMenu.unity");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var go = new GameObject("CRT Main Menu");
        var menu = go.AddComponent<BackroomsMainMenu>();
        if (!string.IsNullOrEmpty(gameScenePath))
            menu.gameSceneName = Path.GetFileNameWithoutExtension(gameScenePath);
        EditorSceneManager.SaveScene(scene, menuPath);

        var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        list.RemoveAll(s => s.path == menuPath);
        list.Insert(0, new EditorBuildSettingsScene(menuPath, true));
        if (!string.IsNullOrEmpty(gameScenePath) && !list.Exists(s => s.path == gameScenePath))
            list.Add(new EditorBuildSettingsScene(gameScenePath, true));
        EditorBuildSettings.scenes = list.ToArray();

        AssetDatabase.SaveAssets();
        Debug.Log("CRT Main Menu scene created: " + menuPath +
                  (string.IsNullOrEmpty(gameScenePath)
                      ? "  (your game scene was never saved - save it, then type its name into 'Game Scene Name')"
                      : "  -> START loads '" + Path.GetFileNameWithoutExtension(gameScenePath) + "'"));
    }

    // Adds the "paused video tape" pause screen (ESC / P) to the currently open game scene.
    [MenuItem("Tools/Backrooms/Add Pause Menu")]
    [MenuItem("GameObject/Backrooms/Pause Menu", false, 11)]
    static void AddPauseMenu()
    {
#if UNITY_2023_1_OR_NEWER
        var existing = Object.FindFirstObjectByType<BackroomsPauseMenu>();
#else
        var existing = Object.FindObjectOfType<BackroomsPauseMenu>();
#endif
        if (existing != null)
        {
            Selection.activeGameObject = existing.gameObject;
            Debug.Log("This scene already has a Pause Menu.");
            return;
        }
        var go = new GameObject("Pause Menu");
        go.AddComponent<BackroomsPauseMenu>();
        Undo.RegisterCreatedObjectUndo(go, "Create Pause Menu");
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }
}
#endif
