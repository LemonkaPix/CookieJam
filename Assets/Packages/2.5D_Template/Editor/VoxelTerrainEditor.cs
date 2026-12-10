using UnityEditor;
using UnityEngine;
using Template25D.Voxel;

namespace Template25D.Editor
{
    /// <summary>
    /// Custom Inspector & SceneView Voxel Brush for VoxelTerrain.
    /// Hold Shift + Left Click in SceneView to place a voxel; hold Ctrl + Left Click to remove a voxel.
    /// </summary>
    [CustomEditor(typeof(VoxelTerrain))]
    public class VoxelTerrainEditor : UnityEditor.Editor
    {
        private bool _enableSceneBrush;
        private VoxelBlockType _brushBlock = VoxelBlockType.Grass;

        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var terrain = (VoxelTerrain)target;

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Voxel Terrain Operations", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate Showcase Valley", GUILayout.Height(28)))
                {
                    Undo.RecordObject(terrain, "Generate Voxel Showcase Valley");
                    terrain.GenerateShowcaseValley(terrain.generationSeed);
                    EditorUtility.SetDirty(terrain);
                }

                if (GUILayout.Button("Randomize Seed", GUILayout.Height(28)))
                {
                    Undo.RecordObject(terrain, "Randomize Voxel Terrain");
                    terrain.GenerateShowcaseValley(Random.Range(1, 99999));
                    EditorUtility.SetDirty(terrain);
                }
            }

            if (GUILayout.Button("Rebuild Voxel Mesh & Collider"))
            {
                terrain.RebuildMesh();
            }

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("SceneView Voxel Brush", EditorStyles.boldLabel);
            _enableSceneBrush = EditorGUILayout.Toggle("Enable Scene Brush", _enableSceneBrush);
            if (_enableSceneBrush)
            {
                _brushBlock = (VoxelBlockType)EditorGUILayout.EnumPopup("Brush Block", _brushBlock);
                EditorGUILayout.HelpBox(
                    "SceneView Controls:\n• Shift + Left Click: Place selected voxel on hit face\n• Ctrl + Left Click: Carve/remove hit voxel",
                    MessageType.Info);
            }
        }

        private void OnSceneGUI()
        {
            if (!_enableSceneBrush)
                return;

            var terrain = (VoxelTerrain)target;
            Event e = Event.current;
            if (e == null) return;

            bool placeMode = e.shift && !e.control;
            bool eraseMode = e.control && !e.shift;
            if (!placeMode && !eraseMode)
                return;

            Ray ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
            var col = terrain.GetComponent<MeshCollider>();
            if (col == null || !col.Raycast(ray, out RaycastHit hit, 250f))
                return;

            Vector3 samplePos = placeMode
                ? hit.point + hit.normal * (terrain.voxelSize * 0.45f)
                : hit.point - hit.normal * (terrain.voxelSize * 0.45f);

            Vector3Int cell = terrain.WorldToGrid(samplePos);
            if (!terrain.IsInBounds(cell.x, cell.y, cell.z))
                return;

            Vector3 boxCenter = terrain.transform.position + new Vector3(cell.x + 0.5f, cell.y + 0.5f, cell.z + 0.5f) * terrain.voxelSize;
            Handles.color = placeMode ? new Color(0.3f, 1f, 0.4f, 0.9f) : new Color(1f, 0.3f, 0.3f, 0.9f);
            Handles.DrawWireCube(boxCenter, Vector3.one * terrain.voxelSize);
            SceneView.RepaintAll();

            if (e.type == EventType.MouseDown && e.button == 0)
            {
                Undo.RecordObject(terrain, placeMode ? "Place Voxel" : "Erase Voxel");
                terrain.SetVoxel(cell.x, cell.y, cell.z, placeMode ? _brushBlock : VoxelBlockType.Air, true);
                EditorUtility.SetDirty(terrain);
                e.Use();
            }
        }
    }
}
