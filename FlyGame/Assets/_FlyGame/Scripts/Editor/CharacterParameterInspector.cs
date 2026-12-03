using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using FlyGame.Characters;
using UnityEditor;
using UnityEngine;

namespace FlyGame.Editor
{
    internal abstract class CharacterParameterInspector : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.UpdateIfRequiredOrScript();
            float previousWidth = EditorGUIUtility.labelWidth;
            try
            {
                EditorGUIUtility.labelWidth = Mathf.Min(260f, EditorGUIUtility.currentViewWidth * 0.63f);
                using (SerializedProperty property = serializedObject.GetIterator())
                    DrawFields(property, target.GetType());
            }
            finally
            {
                EditorGUIUtility.labelWidth = previousWidth;
            }
            serializedObject.ApplyModifiedProperties();
        }

        private void DrawFields(SerializedProperty property, Type type)
        {
            bool enterChildren = true;
            while (property.NextVisible(enterChildren))
            {
                enterChildren = false;
                if (property.propertyPath == "m_Script")
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.PropertyField(property, new GUIContent("脚本"));
                    continue;
                }

                FieldInfo field = FindField(type, property.name);
                GUIContent label = FieldLabel(property, field);
                if (field?.FieldType != typeof(BipedSettings))
                {
                    EditorGUILayout.PropertyField(property, label, true);
                    continue;
                }

                bool expanded = EditorGUILayout.PropertyField(property, label, false);
                DrawBipedSettingsTools(property);
                if (expanded)
                    DrawBipedSettings(property);
            }
        }

        protected virtual void DrawBipedSettingsTools(SerializedProperty settings) { }

        private static void DrawBipedSettings(SerializedProperty settings)
        {
            float previousWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Min(290f, EditorGUIUtility.currentViewWidth * 0.73f);
            try
            {
                using (new EditorGUI.IndentLevelScope())
                using (SerializedProperty fieldProperty = settings.Copy())
                using (SerializedProperty end = settings.GetEndProperty())
                {
                    bool enterChildren = true;
                    bool expanded = true;
                    bool hasGroup = false;
                    while (fieldProperty.NextVisible(enterChildren) && !SerializedProperty.EqualContents(fieldProperty, end))
                    {
                        enterChildren = false;
                        FieldInfo field = FindField(typeof(BipedSettings), fieldProperty.name);
                        CategoryAttribute category = field?.GetCustomAttribute<CategoryAttribute>();
                        if (category != null)
                        {
                            hasGroup = true;
                            expanded = DrawBipedGroup(category.Category);
                        }
                        if (!expanded)
                            continue;
                        using (new EditorGUI.IndentLevelScope(hasGroup ? 1 : 0))
                            EditorGUILayout.PropertyField(fieldProperty, FieldLabel(fieldProperty, field), true);
                    }
                }
            }
            finally
            {
                EditorGUIUtility.labelWidth = previousWidth;
            }
        }

        private static bool DrawBipedGroup(string category)
        {
            string key = "FlyGame.BipedSettings." + category;
            bool defaultOpen = category == "落脚与夹角" || category == "承重与下压" || category == "跳跃";
            bool expanded = SessionState.GetBool(key, defaultOpen);
            bool result = EditorGUILayout.Foldout(expanded, category, true);
            if (result != expanded)
                SessionState.SetBool(key, result);
            return result;
        }

        private static FieldInfo FindField(Type type, string name)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic
                | BindingFlags.DeclaredOnly;
            for (Type declaringType = type; declaringType != null; declaringType = declaringType.BaseType)
            {
                FieldInfo field = declaringType.GetField(name, flags);
                if (field != null)
                    return field;
            }
            return null;
        }

        private static GUIContent FieldLabel(SerializedProperty property, FieldInfo field)
        {
            string label = field?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? property.displayName;
            string tooltip = property.tooltip;
            return new GUIContent(label, string.IsNullOrEmpty(tooltip) ? label : label + "\n" + tooltip);
        }
    }

    [CustomEditor(typeof(PlayerBipedController)), CanEditMultipleObjects]
    internal sealed class BipedControllerInspector : CharacterParameterInspector
    {
        private string[] presetPaths;
        private GUIContent[] presetNames;
        private int selectedPreset;
        private string selectedDescription;
        private string presetStatus;
        private MessageType presetStatusType;
        private bool savingPreset;
        private string saveName;
        private string saveDescription;

        protected override void DrawBipedSettingsTools(SerializedProperty settings)
        {
            if (presetPaths == null)
                RefreshPresets();

            using (new EditorGUI.IndentLevelScope())
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(presetPaths.Length == 0))
                    {
                        int choice = EditorGUILayout.Popup(new GUIContent("参数预设"), selectedPreset, presetNames);
                        if (choice != selectedPreset)
                        {
                            selectedPreset = choice;
                            ReadSelectedDescription();
                        }
                        if (GUILayout.Button("应用", GUILayout.ExpandWidth(false)))
                            ApplyPreset(settings);
                    }
                    using (new EditorGUI.DisabledScope(serializedObject.isEditingMultipleObjects))
                    {
                        if (GUILayout.Button(new GUIContent("保存当前…", "将当前组件中的双足参数写入预设，包括试玩中临时调整的参数。"),
                                GUILayout.ExpandWidth(false)))
                        {
                            savingPreset = !savingPreset;
                            if (savingPreset)
                            {
                                saveName = "自定义_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
                                saveDescription = string.Empty;
                            }
                        }
                    }
                    if (GUILayout.Button("刷新", GUILayout.ExpandWidth(false)))
                        RefreshPresets(SelectedPath);
                }

                if (!string.IsNullOrEmpty(selectedDescription))
                    EditorGUILayout.HelpBox(selectedDescription, MessageType.None);
                if (savingPreset && !serializedObject.isEditingMultipleObjects)
                    DrawSavePreset(settings);
                if (!string.IsNullOrEmpty(presetStatus))
                    EditorGUILayout.HelpBox(presetStatus, presetStatusType);
            }
        }

        private string SelectedPath => selectedPreset >= 0 && selectedPreset < presetPaths.Length ? presetPaths[selectedPreset] : null;

        private void RefreshPresets(string preferred = null)
        {
            presetPaths = Array.Empty<string>();
            presetNames = new[] { new GUIContent("暂无预设") };
            selectedPreset = 0;
            selectedDescription = string.Empty;
            presetStatus = null;
            try
            {
                presetPaths = BipedPresetLibrary.List();
                if (presetPaths.Length == 0)
                    return;
                presetNames = Array.ConvertAll(presetPaths, path => new GUIContent(Path.GetFileNameWithoutExtension(path)));
                selectedPreset = Mathf.Max(0, Array.IndexOf(presetPaths, preferred));
                ReadSelectedDescription();
            }
            catch (Exception error) when (BipedPresetLibrary.IsFileError(error))
            {
                ReportPresetError(error, "无法列出预设，请检查配置目录权限。");
            }
        }

        private void ReadSelectedDescription()
        {
            presetStatus = null;
            selectedDescription = string.Empty;
            try
            {
                BipedPresetLibrary.Read(SelectedPath, out selectedDescription);
            }
            catch (Exception error) when (BipedPresetLibrary.IsFileError(error))
            {
                ReportPresetError(error, "无法读取此预设，请检查 JSON 格式和文件权限。");
            }
        }

        private void ApplyPreset(SerializedProperty settings)
        {
            try
            {
                BipedSettings values = BipedPresetLibrary.Read(SelectedPath, out _);
                settings.boxedValue = values;
                Undo.SetCurrentGroupName("应用双足参数预设");
                serializedObject.ApplyModifiedProperties();
                presetStatus = Application.isPlaying ? "已应用到本次试玩。" : "已应用预设。";
                presetStatusType = MessageType.Info;
                GUIUtility.ExitGUI();
            }
            catch (Exception error) when (BipedPresetLibrary.IsFileError(error))
            {
                ReportPresetError(error, "无法应用此预设，请检查 JSON 格式和文件权限。");
            }
        }

        private void DrawSavePreset(SerializedProperty settings)
        {
            saveName = EditorGUILayout.TextField("预设名称", saveName);
            saveDescription = EditorGUILayout.TextField("一句话描述", saveDescription);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("取消", GUILayout.ExpandWidth(false)))
                    savingPreset = false;
                if (!GUILayout.Button("写入预设", GUILayout.ExpandWidth(false)))
                    return;
            }

            try
            {
                string path = BipedPresetLibrary.PathForName(saveName);
                bool overwrite = File.Exists(path);
                if (overwrite && !EditorUtility.DisplayDialog("替换预设", "同名预设已存在。要用当前参数替换它吗？", "替换", "取消"))
                    return;
                BipedPresetLibrary.Write(path, (BipedSettings)settings.boxedValue, saveDescription, overwrite);
                savingPreset = false;
                RefreshPresets(path);
                presetStatus = "已保存当前双足参数。";
                presetStatusType = MessageType.Info;
            }
            catch (Exception error) when (BipedPresetLibrary.IsFileError(error))
            {
                ReportPresetError(error, "无法保存预设，请检查名称和配置目录权限。");
            }
        }

        private void ReportPresetError(Exception error, string fallback)
        {
            presetStatus = error is InvalidDataException ? error.Message : fallback;
            presetStatusType = MessageType.Error;
        }
    }

    [CustomEditor(typeof(BipedPose)), CanEditMultipleObjects]
    internal sealed class BipedPoseInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(PlayerThirdPersonCamera)), CanEditMultipleObjects]
    internal sealed class ThirdPersonCameraInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(PlayerBipedInput)), CanEditMultipleObjects]
    internal sealed class BipedInputInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(BipedStatusHud)), CanEditMultipleObjects]
    internal sealed class BipedHudInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(BipedPracticePlatform)), CanEditMultipleObjects]
    internal sealed class PracticePlatformInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(Player)), CanEditMultipleObjects]
    internal sealed class PlayerInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(Limb), true), CanEditMultipleObjects]
    internal sealed class CharacterLimbInspector : CharacterParameterInspector { }

    [CustomEditor(typeof(PurpleAndroidRagdollStage)), CanEditMultipleObjects]
    internal sealed class RagdollStageInspector : CharacterParameterInspector { }
}
