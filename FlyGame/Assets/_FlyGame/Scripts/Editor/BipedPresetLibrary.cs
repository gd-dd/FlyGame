using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using FlyGame.Characters;
using UnityEngine;

namespace FlyGame.Editor
{
    internal static class BipedPresetLibrary
    {
        [Serializable]
        private sealed class Metadata
        {
            public string description;
        }

        private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Dictionary<string, Type> FieldTypes = GetFieldTypes();
        internal static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "Configs", "Character3C"));

        internal static string[] List()
        {
            string folder = Folder;
            if (!Directory.Exists(folder))
                return Array.Empty<string>();
            string[] paths = Directory.GetFiles(folder, "*.json");
            Array.Sort(paths, StringComparer.OrdinalIgnoreCase);
            return paths;
        }

        internal static string PathForName(string name)
        {
            string filename = name.Trim();
            if (filename.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                filename = filename.Substring(0, filename.Length - ".json".Length).Trim();
            if (filename.Length == 0 || filename.EndsWith(".", StringComparison.Ordinal)
                || filename.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("请输入有效的预设名称。");
            return Path.Combine(Folder, filename + ".json");
        }

        internal static BipedSettings Read(string path, out string description)
        {
            string json = File.ReadAllText(path, Utf8);
            XElement root;
            using (XmlDictionaryReader reader = JsonReaderWriterFactory.CreateJsonReader(Utf8.GetBytes(json), XmlDictionaryReaderQuotas.Max))
                root = XElement.Load(reader);
            if ((string)root.Attribute("type") != "object")
                throw new InvalidDataException("预设的最外层需要是 JSON 对象。");

            description = string.Empty;
            var names = new HashSet<string>(StringComparer.Ordinal);
            int count = 0;
            foreach (XElement entry in root.Elements())
            {
                string name = entry.Name.LocalName;
                if (!names.Add(name))
                    throw new InvalidDataException("预设中有重复的字段。");
                if (name == "description" && (string)entry.Attribute("type") == "string")
                    description = entry.Value;
                if (!FieldTypes.TryGetValue(name, out Type fieldType))
                    continue;
                if (!MatchesFieldType(entry, fieldType))
                    throw new InvalidDataException($"参数「{name}」的数值格式无效。");
                count++;
            }
            if (count == 0)
                throw new InvalidDataException("预设没有包含可识别的双足参数。");

            var settings = new BipedSettings();
            JsonUtility.FromJsonOverwrite(json, settings);
            return settings;
        }

        internal static void Write(string path, BipedSettings settings, string description, bool overwrite)
        {
            string detail = description.Trim();
            if (detail.Length == 0)
                detail = Path.GetFileNameWithoutExtension(path);
            string metadata = JsonUtility.ToJson(new Metadata { description = detail });
            string values = JsonUtility.ToJson(settings, true);
            string json = metadata.Substring(0, metadata.Length - 1) + "," + values.Substring(1) + "\n";

            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            string tempPath = Path.Combine(folder, Path.GetRandomFileName() + ".tmp");
            try
            {
                File.WriteAllText(tempPath, json, Utf8);
                if (overwrite)
                    File.Replace(tempPath, path, null);
                else
                    File.Move(tempPath, path);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }

        internal static bool IsFileError(Exception error) =>
            error is IOException || error is UnauthorizedAccessException || error is InvalidDataException
            || error is ArgumentException || error is XmlException || error is UnityException;

        private static Dictionary<string, Type> GetFieldTypes()
        {
            var fields = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (FieldInfo field in typeof(BipedSettings).GetFields(BindingFlags.Instance | BindingFlags.Public))
                fields.Add(field.Name, field.FieldType);
            return fields;
        }

        private static bool MatchesFieldType(XElement element, Type type)
        {
            if (type == typeof(bool))
                return (string)element.Attribute("type") == "boolean" && bool.TryParse(element.Value, out _);
            if (type == typeof(LayerMask))
            {
                XElement bits = element.Element("m_Bits");
                return (string)element.Attribute("type") == "object" && bits != null && (string)bits.Attribute("type") == "number"
                    && (int.TryParse(bits.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                        || uint.TryParse(bits.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _));
            }

            if ((string)element.Attribute("type") != "number")
                return false;
            if (type == typeof(int))
                return int.TryParse(element.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
            return float.TryParse(element.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
                && !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
