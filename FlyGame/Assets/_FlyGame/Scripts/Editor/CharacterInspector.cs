// 白盒角色检查器。读取各组件的中文名称、单位和提示，并展示控制器刚刚算出的物理量。
// 计算：遍历序列化字段，使用原字段类型绘制。返回：无。副作用：编辑参数，支持多选与撤销。
// 位置导读：第 15 行 OnInspectorGUI，第 46 行 DrawMotion。
using System.Reflection;
using FlyGame.Characters;
using UnityEditor;
using UnityEngine;

namespace FlyGame.EditorTools
{
    internal abstract class CharacterInspector : UnityEditor.Editor
    {
        private bool expanded;

        public override void OnInspectorGUI()
        {
            serializedObject.UpdateIfRequiredOrScript();
            float oldWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(235f, EditorGUIUtility.currentViewWidth * 0.62f);
            try
            {
                using SerializedProperty field = serializedObject.GetIterator();
                bool descend = true;
                while (field.NextVisible(descend))
                {
                    descend = false;
                    if (field.name == "m_Script")
                        continue;

                    FieldInfo info = target.GetType().GetField(field.name,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    string name = info?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? field.displayName;
                    string hint = info?.GetCustomAttribute<TooltipAttribute>()?.tooltip ?? field.tooltip;
                    EditorGUILayout.PropertyField(field, new GUIContent(name, hint), true);
                }
                serializedObject.ApplyModifiedProperties();
                if (target is PlayerController player && targets.Length == 1)
                    DrawMotion(player);
            }
            finally
            {
                EditorGUIUtility.labelWidth = oldWidth;
            }
        }

        private void DrawMotion(PlayerController player)
        {
            if (!Application.isPlaying || !player.isActiveAndEnabled || !player.gameObject.scene.IsValid())
                return;

            expanded = EditorGUILayout.Foldout(expanded, "实时物理量（只读）", true);
            if (!expanded)
                return;

            EditorGUILayout.LabelField("运动状态", player.StateName);
            EditorGUILayout.LabelField("身体控制度", player.Balance.ToString("P1"));
            EditorGUILayout.LabelField("质量（千克）", player.Mass.ToString("F2"));
            EditorGUILayout.LabelField("刚度（牛/米）", player.Stiffness.ToString("F1"));
            EditorGUILayout.LabelField("阻尼（牛秒/米）", player.Damping.ToString("F1"));
            EditorGUILayout.LabelField("目标高度（米）", player.TargetHeight.ToString("F3"));
            EditorGUILayout.LabelField("当前支撑力（牛）", player.NormalForce.magnitude.ToString("F1"));
            EditorGUILayout.LabelField("当前牵引力（牛）", player.TangentForce.magnitude.ToString("F1"));
            EditorGUILayout.LabelField("可用牵引力上限（牛）", player.TractionLimit.ToString("F1"));
            EditorGUILayout.LabelField("实际速度（米/秒）", player.Velocity.ToString("F2"));
            EditorGUILayout.LabelField("地面点速度（米/秒）", player.GroundVelocity.ToString("F2"));
        }

        public override bool RequiresConstantRepaint() => Application.isPlaying && expanded;
    }

    [CustomEditor(typeof(PlayerController)), CanEditMultipleObjects]
    internal sealed class CharacterInspector_Player : CharacterInspector { }

    [CustomEditor(typeof(PlayerInput)), CanEditMultipleObjects]
    internal sealed class CharacterInspector_Input : CharacterInspector { }

    [CustomEditor(typeof(PlayerThirdPersonCamera)), CanEditMultipleObjects]
    internal sealed class CharacterInspector_Camera : CharacterInspector { }

    [CustomEditor(typeof(GravityField)), CanEditMultipleObjects]
    internal sealed class CharacterInspector_Gravity : CharacterInspector { }

    [CustomEditor(typeof(PracticePlatform)), CanEditMultipleObjects]
    internal sealed class CharacterInspector_Platform : CharacterInspector { }

    [CustomEditor(typeof(PlayerDiagnostics)), CanEditMultipleObjects]
    internal sealed class CharacterInspector_Diagnostics : CharacterInspector { }
}
