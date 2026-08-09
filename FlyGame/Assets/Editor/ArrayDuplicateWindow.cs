using UnityEngine;
using UnityEditor;

public class ArrayDuplicateWindow : EditorWindow
{
    private Vector3 offset = new Vector3(2, 0, 0);
    private int countX = 5;
    private int countY = 1;
    private int countZ = 1;

    [MenuItem("Tools/阵列复制窗口 %#D")]
    static void ShowWindow()
    {
        GetWindow<ArrayDuplicateWindow>("阵列复制");
    }

    void OnGUI()
    {
        GUILayout.Label("阵列参数", EditorStyles.boldLabel);

        offset = EditorGUILayout.Vector3Field("间距", offset);
        countX = EditorGUILayout.IntField("X 数量", countX);
        countY = EditorGUILayout.IntField("Y 数量", countY);
        countZ = EditorGUILayout.IntField("Z 数量", countZ);

        int total = countX * countY * countZ - 1;
        EditorGUILayout.HelpBox($"将生成 {total} 个副本", MessageType.Info);

        EditorGUI.BeginDisabledGroup(Selection.activeGameObject == null);
        if (GUILayout.Button("阵列复制", GUILayout.Height(30)))
        {
            DuplicateArray();
        }
        EditorGUI.EndDisabledGroup();

        if (Selection.activeGameObject == null)
            EditorGUILayout.HelpBox("请先在 Hierarchy 中选中一个物体", MessageType.Warning);
    }

    void DuplicateArray()
    {
        GameObject source = Selection.activeGameObject;
        if (source == null) return;

        Undo.SetCurrentGroupName("Array Duplicate");
        int undoGroup = Undo.GetCurrentGroup();

        for (int x = 0; x < countX; x++)
        for (int y = 0; y < countY; y++)
        for (int z = 0; z < countZ; z++)
        {
            if (x == 0 && y == 0 && z == 0) continue;

            Vector3 pos = source.transform.position
                + new Vector3(x * offset.x, y * offset.y, z * offset.z);

            GameObject clone;
            var prefabSource = PrefabUtility.GetCorrespondingObjectFromSource(source);
            if (prefabSource != null)
                clone = (GameObject)PrefabUtility.InstantiatePrefab(prefabSource);
            else
                clone = Instantiate(source);

            clone.name = source.name;
            clone.transform.position = pos;
            clone.transform.rotation = source.transform.rotation;
            clone.transform.localScale = source.transform.localScale;
            clone.transform.SetParent(source.transform.parent);
            Undo.RegisterCreatedObjectUndo(clone, "");
        }

        Undo.CollapseUndoOperations(undoGroup);
    }
}
