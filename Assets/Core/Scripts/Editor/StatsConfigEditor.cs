using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Blocks.Gameplay.Core;
using System.Collections.Generic;

/// <summary>
/// Custom editor for <see cref="StatsConfig"/> that provides code generation functionality.
/// Scans all StatsConfig assets in the project and generates a StatKeys.cs file containing
/// pre-hashed constants for efficient stat lookups.
/// </summary>
[CustomEditor(typeof(StatsConfig))]
public class StatsConfigEditor : Editor
{
    #region Unity Methods

    /// <summary>
    /// Draws the default inspector with an additional button to generate StatKeys.cs.
    /// </summary>
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space(20);
        if (GUILayout.Button("Generate/Update StatKeys.cs", GUILayout.Height(40)))
        {
            GenerateStatKeysFromAllConfigs();
        }
    }

    #endregion

    #region Private Methods

    static readonly HashSet<string> k_CSharpKeywords = new HashSet<string>
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const",
        "continue", "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern",
        "false", "finally", "fixed", "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface",
        "internal", "is", "lock", "long", "namespace", "new", "null", "object", "operator", "out", "override",
        "params", "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true", "try", "typeof",
        "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile", "while"
    };

    /// <summary>
    /// Turns a stat name into a valid C# field name. Keeps letters and digits from any language,
    /// prefixes names that start with a digit, and escapes C# keywords. Returns an empty string
    /// when the name has nothing usable.
    /// </summary>
    static string ToFieldName(string statName)
    {
        var sb = new StringBuilder(statName.Length);
        foreach (char c in statName)
        {
            if (char.IsLetterOrDigit(c) || c == '_') sb.Append(c);
        }

        string fieldName = sb.ToString();
        if (fieldName.Length == 0) return string.Empty;
        if (char.IsDigit(fieldName[0])) fieldName = "_" + fieldName;
        if (k_CSharpKeywords.Contains(fieldName)) fieldName = "@" + fieldName;
        return fieldName;
    }

    static string ToStringLiteral(string value)
    {
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n").Replace("\t", "\\t");
    }

    static string ToXmlComment(string value)
    {
        return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\r", " ").Replace("\n", " ");
    }

    private void GenerateStatKeysFromAllConfigs()
    {
        string folderPath = Application.dataPath + "/Core/Scripts/Runtime/Generated";
        string filePath = folderPath + "/StatKeys.cs";

        if (!Directory.Exists(folderPath)) Directory.CreateDirectory(folderPath);

        var guids = AssetDatabase.FindAssets("t:StatsConfig");

        // Track all unique stats across all configs to detect field name collisions
        var allStats = new Dictionary<string, (string statName, string sourcePath)>();
        int duplicateCount = 0;

        foreach (var guid in guids)
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var config = AssetDatabase.LoadAssetAtPath<StatsConfig>(path);

            if (config == null || config.stats == null) continue;

            foreach (var stat in config.stats)
            {
                if (stat == null || string.IsNullOrEmpty(stat.statName)) continue;

                // Sanitize stat name to a valid C# identifier
                string fieldName = ToFieldName(stat.statName);
                if (string.IsNullOrEmpty(fieldName))
                {
                    Debug.LogWarning($"[StatKeys] Skipped stat '{stat.statName}' in '{path}': its name has no letters or digits to make a field name from.");
                    continue;
                }

                if (allStats.ContainsKey(fieldName))
                {
                    // Warn about true collisions where different stat names map to the same field name
                    if (allStats[fieldName].statName != stat.statName)
                    {
                        Debug.LogWarning($"[StatKeys] Field name collision: '{stat.statName}' in '{path}' conflicts with '{allStats[fieldName].statName}' from '{allStats[fieldName].sourcePath}'");
                        duplicateCount++;
                    }
                }
                else
                {
                    allStats[fieldName] = (stat.statName, path);
                }
            }
        }

        StringBuilder sb = new StringBuilder();
        sb.AppendLine("// ========================================================");
        sb.AppendLine("// AUTO-GENERATED FILE. DO NOT MODIFY MANUALLY.");
        sb.AppendLine("// Generated by StatsConfigEditor from all StatsConfig assets");
        sb.AppendLine("// ========================================================");
        sb.AppendLine("using UnityEngine;");
        sb.AppendLine();
        sb.AppendLine("namespace Blocks.Gameplay.Core");
        sb.AppendLine("{");
        sb.AppendLine("    public static class StatKeys");
        sb.AppendLine("    {");

        foreach (var kvp in allStats)
        {
            string fieldName = kvp.Key;
            string statName = kvp.Value.statName;
            string sourcePath = kvp.Value.sourcePath;

            sb.AppendLine($"        /// <summary>Hash for '{ToXmlComment(statName)}' (from {ToXmlComment(sourcePath)})</summary>");
            sb.AppendLine($"        public static readonly int {fieldName} = Animator.StringToHash(\"{ToStringLiteral(statName)}\");");
        }

        sb.AppendLine("    }");
        sb.AppendLine("}");

        File.WriteAllText(filePath, sb.ToString());
        AssetDatabase.Refresh();

        string message = $"StatKeys.cs updated! Generated {allStats.Count} keys from {guids.Length} StatsConfig asset(s).";
        if (duplicateCount > 0)
        {
            Debug.LogWarning($"<color=#FFFF44><b>{message}</b></color> ({duplicateCount} collision(s) detected - check warnings above)");
        }
        else
        {
            Debug.Log($"<color=#44FF44><b>{message}</b></color>");
        }
    }

    #endregion
}
