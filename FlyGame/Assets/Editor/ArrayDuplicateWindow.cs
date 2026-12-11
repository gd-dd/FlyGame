// 阵列复制窗口。
// 输入：当前选中物体、三轴间距和三轴数量。
// 计算：逐格计算世界位置，跳过原物体所在格，并尽量保留预制体连接。
// 返回：窗口事件和复制命令均无返回值。
// 效果：在场景创建副本，把本次阵列归入同一个撤销组。
// 位置导读：第 18 行 ShowWindow，第 23 行 OnGUI，第 29 行 DrawParameters，第 53 行 DuplicateArray，第 70 行 DuplicateAt。
using UnityEngine;
using UnityEditor;

public class ArrayDuplicateWindow : EditorWindow
{
    private Vector3 offset = new Vector3(2, 0, 0);
    private int countX = 5;
    private int countY = 1;
    private int countZ = 1;

    [MenuItem("Tools/阵列复制窗口 %#D")]
    private static void ShowWindow()
    {
        GetWindow<ArrayDuplicateWindow>("阵列复制");
    }

    private void OnGUI()
    {
        DrawParameters();
        DrawDuplicateAction();
    }

    private void DrawParameters()
    {
        GUILayout.Label("阵列参数", EditorStyles.boldLabel);

        offset = EditorGUILayout.Vector3Field("间距", offset);
        countX = EditorGUILayout.IntField("X 数量", countX);
        countY = EditorGUILayout.IntField("Y 数量", countY);
        countZ = EditorGUILayout.IntField("Z 数量", countZ);

        int total = countX * countY * countZ - 1;
        EditorGUILayout.HelpBox($"将生成 {total} 个副本", MessageType.Info);
    }

    private void DrawDuplicateAction()
    {
        GameObject source = Selection.activeGameObject;
        using (new EditorGUI.DisabledScope(source == null))
            if (GUILayout.Button("阵列复制", GUILayout.Height(30)))
                DuplicateArray(source);

        if (source == null)
            EditorGUILayout.HelpBox("请先在 Hierarchy 中选中一个物体", MessageType.Warning);
    }

    private void DuplicateArray(GameObject source)
    {
        if (source == null)
            return;

        Undo.SetCurrentGroupName("Array Duplicate");
        int undoGroup = Undo.GetCurrentGroup();

        for (int x = 0; x < countX; x++)
            for (int y = 0; y < countY; y++)
                for (int z = 0; z < countZ; z++)
                    if (x != 0 || y != 0 || z != 0)
                        DuplicateAt(source, new Vector3(x * offset.x, y * offset.y, z * offset.z));

        Undo.CollapseUndoOperations(undoGroup);
    }

    private static void DuplicateAt(GameObject source, Vector3 displacement)
    {
        Vector3 position = source.transform.position + displacement;
        var prefabSource = PrefabUtility.GetCorrespondingObjectFromSource(source);
        GameObject clone = prefabSource != null
            ? (GameObject)PrefabUtility.InstantiatePrefab(prefabSource)
            : Instantiate(source);

        clone.name = source.name;
        clone.transform.position = position;
        clone.transform.rotation = source.transform.rotation;
        clone.transform.localScale = source.transform.localScale;
        clone.transform.SetParent(source.transform.parent);
        Undo.RegisterCreatedObjectUndo(clone, "");
    }
}
