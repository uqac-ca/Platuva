using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Map;
using Platuva.Multiplayer;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Platuva.Editor
{
    // Adds the building components to a scene and wires them to the board and the tile placer
    static class BuildingsSetup
    {
        const string SandboxPath = "Assets/Scenes/VillageTest.unity";
        const string SourcePath = "Assets/Scenes/MapTest.unity";

        [MenuItem("Platuva/Add Buildings To Scene")]
        static void Setup()
        {
            if (Object.FindObjectOfType<Settlements>())
            {
                Debug.LogWarning("The scene already has Settlements");
                return;
            }

            var placer = AddBuildings();
            if (!placer) return;

            // Test loop for scenes with the local TilePlacer, the real game loop calls the placer itself
            var tiles = Object.FindObjectOfType<TilePlacer>();
            if (tiles && !Object.FindObjectOfType<TurnTilePlacer>())
            {
                var game = placer.gameObject.AddComponent<LocalGame>();
                Set(game, ("board", Object.FindObjectOfType<Board>()), ("tiles", tiles),
                    ("settlements", placer.GetComponent<Settlements>()), ("builder", placer));
            }

            EditorSceneManager.MarkSceneDirty(placer.gameObject.scene);
            Selection.activeGameObject = placer.gameObject;
        }

        // Copy of MapTest with a random island and free building, also added to the build list so Bootstrap can load it
        [MenuItem("Platuva/Create Building Sandbox Scene")]
        static void CreateSandbox()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(SandboxPath))
            {
                // Opened as is, only fields added since it was made are filled
                var existing = EditorSceneManager.OpenScene(SandboxPath);
                var current = Object.FindObjectOfType<BuildingSandbox>();
                if (current && !new SerializedObject(current).FindProperty("ghostMaterial").objectReferenceValue)
                {
                    Set(current, ("ghostMaterial", GhostMaterial));
                    EditorSceneManager.SaveScene(existing);
                }
                Debug.Log($"{SandboxPath} already exists, opened it");
                return;
            }

            AssetDatabase.CopyAsset(SourcePath, SandboxPath);
            var scene = EditorSceneManager.OpenScene(SandboxPath);

            foreach (var game in Object.FindObjectsOfType<LocalGame>()) Object.DestroyImmediate(game);
            var settlements = Object.FindObjectOfType<Settlements>();
            var placer = settlements ? settlements.GetComponent<BuildingPlacer>() : AddBuildings();
            if (!placer) return;

            var tiles = Object.FindObjectOfType<TilePlacer>();
            var sandbox = placer.gameObject.AddComponent<BuildingSandbox>();
            var tileSource = tiles ? new SerializedObject(tiles) : null;
            Set(sandbox,
                ("board", Object.FindObjectOfType<Board>()),
                ("tilePrefab", tileSource?.FindProperty("tilePrefab").objectReferenceValue),
                ("biomes", FindBiomes(tiles)),
                ("settlements", placer.GetComponent<Settlements>()),
                ("builder", placer),
                ("ghostMaterial", GhostMaterial),
                ("tiles", tiles));

            EditorSceneManager.SaveScene(scene);

            var buildScenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!buildScenes.Exists(s => s.path == SandboxPath))
            {
                buildScenes.Add(new EditorBuildSettingsScene(SandboxPath, true));
                EditorBuildSettings.scenes = buildScenes.ToArray();
            }
            Selection.activeGameObject = placer.gameObject;
        }

        static BuildingPlacer AddBuildings()
        {
            var board = Object.FindObjectOfType<Board>();
            if (!board)
            {
                Debug.LogError("No Board in the open scene");
                return null;
            }

            var go = new GameObject("Buildings");
            Undo.RegisterCreatedObjectUndo(go, "Add Buildings");
            var settlements = go.AddComponent<Settlements>();
            var view = go.AddComponent<BuildingView>();
            var placer = go.AddComponent<BuildingPlacer>();

            Set(settlements, ("board", board), ("biomes", FindBiomes(Object.FindObjectOfType<TilePlacer>(), Object.FindObjectOfType<TurnTilePlacer>())));
            Set(view, ("settlements", settlements));
            Set(placer, ("settlements", settlements), ("view", view), ("ghostMaterial", GhostMaterial));
            return placer;
        }

        static Material GhostMaterial => AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Ghost.mat");

        static BiomeSet FindBiomes(params Object[] placers)
        {
            foreach (var placer in placers)
            {
                if (!placer) continue;
                if (new SerializedObject(placer).FindProperty("biomes")?.objectReferenceValue is BiomeSet set) return set;
            }

            var guids = AssetDatabase.FindAssets("t:BiomeSet");
            return guids.Length > 0 ? AssetDatabase.LoadAssetAtPath<BiomeSet>(AssetDatabase.GUIDToAssetPath(guids[0])) : null;
        }

        static void Set(Object target, params (string name, Object value)[] fields)
        {
            var serialized = new SerializedObject(target);
            foreach (var (name, value) in fields) serialized.FindProperty(name).objectReferenceValue = value;
            serialized.ApplyModifiedProperties();
        }
    }
}
