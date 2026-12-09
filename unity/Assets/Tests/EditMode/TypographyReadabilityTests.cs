using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace PetTower.Tests
{
    /// <summary>
    /// 全局 UI 大字阶护眼门禁：防止后续迭代把任意运行时界面字号回退到 &lt;26px（1080×1920 设计像素）。
    /// 仅豁免与微信原生首屏 textConfig 像素对齐的 LoadingScreenView.cs。
    /// 纯 C# 实现，在 Unity EditMode 与无头 Headless NUnit 校验中均可直接执行。
    /// </summary>
    public sealed class TypographyReadabilityTests
    {
        private const int DesignFloorPx = 30;
        private const float BattleLogicScale = 1.44f;

        private static string ResolveUiScriptsDir()
        {
            string[] roots =
            {
                Environment.CurrentDirectory,
                AppContext.BaseDirectory,
            };

            foreach (string start in roots)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string candidate1 = Path.Combine(dir.FullName, "unity", "Assets", "Scripts", "UI");
                    if (Directory.Exists(candidate1)) return candidate1;
                    string candidate2 = Path.Combine(dir.FullName, "Assets", "Scripts", "UI");
                    if (Directory.Exists(candidate2)) return candidate2;
                }
            }

            Assert.IsTrue(false, $"无法定位 unity/Assets/Scripts/UI（cwd={Environment.CurrentDirectory}, base={AppContext.BaseDirectory}）");
            return string.Empty;
        }

        [Test]
        public void UiTheme_FontScaleHierarchy_MeetsComfortFloor()
        {
            string uiKitPath = Path.Combine(ResolveUiScriptsDir(), "UiKit.cs");
            Assert.IsTrue(File.Exists(uiKitPath), $"缺少 UiKit.cs: {uiKitPath}");
            string src = File.ReadAllText(uiKitPath);

            var expectedFloors = new (string Name, int Floor)[]
            {
                ("FontMin", DesignFloorPx),
                ("FontBody", 32),
                ("FontSubBtn", 36),
                ("FontCta", 42),
                ("FontTitle", 50),
            };

            foreach (var (name, floor) in expectedFloors)
            {
                var m = Regex.Match(src, $@"public\s+const\s+int\s+{name}\s*=\s*(\d+)\s*;");
                Assert.IsTrue(m.Success, $"UiTheme 缺少大字阶常量定义: {name}");
                int val = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                Assert.GreaterOrEqual(val, floor, $"UiTheme.{name}={val} 低于舒适下限 {floor}px");
            }
        }

        [Test]
        public void AllGameplayAndMetaUiScripts_EnforceMinimum30PxFontSize()
        {
            string uiDir = ResolveUiScriptsDir();

            var violations = new List<string>();
            var fontAssignRx = new Regex(@"\.fontSize\s*=\s*(\d+(?:\.\d+)?)\s*f?", RegexOptions.Compiled);
            var battleFontRx = new Regex(@"\bFontPx\(\s*(\d+(?:\.\d+)?)\s*f?\s*\)", RegexOptions.Compiled);
            var helperCallRx = new Regex(@"UiKit\.(CreateText|CreateButton|CreateActionButton|CreateShopPillButton)\s*\(", RegexOptions.Compiled);
            var namedFontArgRx = new Regex(@"^(?:fontSize|subFontSize|labelFontSize)\s*:\s*(.+)$", RegexOptions.Compiled);
            var numLiteralRx = new Regex(@"(?<![\w\.])(\d+(?:\.\d+)?)\s*f?(?![\w\.])", RegexOptions.Compiled);

            foreach (string filePath in Directory.GetFiles(uiDir, "*.cs", SearchOption.AllDirectories))
            {
                string fileName = Path.GetFileName(filePath);
                if (string.Equals(fileName, "LoadingScreenView.cs", StringComparison.OrdinalIgnoreCase))
                    continue;

                string rel = filePath.Replace('\\', '/');
                int uiIdx = rel.IndexOf("/Scripts/UI/", StringComparison.Ordinal);
                if (uiIdx >= 0) rel = rel.Substring(uiIdx + "/Scripts/UI/".Length);

                string text = File.ReadAllText(filePath);

                foreach (Match m in fontAssignRx.Matches(text))
                {
                    float val = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    if (val < DesignFloorPx)
                        violations.Add($"{rel}:{CountLine(text, m.Index)} .fontSize = {val} (< {DesignFloorPx})");
                }

                foreach (Match m in battleFontRx.Matches(text))
                {
                    float val = float.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
                    float designPx = val * BattleLogicScale;
                    if (designPx < DesignFloorPx - 0.1f)
                        violations.Add($"{rel}:{CountLine(text, m.Index)} FontPx({val}) => {designPx:F1}px (< {DesignFloorPx})");
                }

                foreach (Match m in helperCallRx.Matches(text))
                {
                    string fn = m.Groups[1].Value;
                    string argsStr = ExtractBalancedArgs(text, m.Index + m.Length);
                    var args = SplitTopLevelArgs(argsStr);
                    string expr = null;
                    foreach (string a in args)
                    {
                        var nm = namedFontArgRx.Match(a);
                        if (nm.Success)
                        {
                            expr = nm.Groups[1].Value.Trim();
                            break;
                        }
                    }

                    if (expr == null && fn == "CreateText" && args.Count > 3)
                        expr = args[3];
                    else if (expr == null && fn == "CreateButton" && args.Count > 5)
                        expr = args[5];

                    if (string.IsNullOrEmpty(expr) || expr.Contains("FontPx") || expr.Contains("Mathf."))
                        continue;

                    foreach (Match nm in numLiteralRx.Matches(expr))
                    {
                        float val = float.Parse(nm.Groups[1].Value, CultureInfo.InvariantCulture);
                        if (val >= 6f && val < DesignFloorPx)
                        {
                            violations.Add($"{rel}:{CountLine(text, m.Index)} UiKit.{fn} fontSize='{expr}' (< {DesignFloorPx})");
                            break;
                        }
                    }
                }
            }

            Assert.AreEqual(
                0,
                violations.Count,
                $"检测到低于 {DesignFloorPx}px 设计字号的 UI 代码，请放大字号与容器以保持手机护眼可读性:\n" + string.Join("\n", violations));
        }

        private static int CountLine(string text, int index)
        {
            int line = 1;
            for (int i = 0; i < index && i < text.Length; i++)
                if (text[i] == '\n') line++;
            return line;
        }

        private static string ExtractBalancedArgs(string text, int start)
        {
            int depth = 1;
            int i = start;
            bool inStr = false;
            bool esc = false;
            while (i < text.Length && depth > 0)
            {
                char c = text[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                }
                else
                {
                    if (c == '"') inStr = true;
                    else if (c == '(') depth++;
                    else if (c == ')') depth--;
                }
                i++;
            }
            return i > start ? text.Substring(start, Math.Max(0, i - start - 1)) : string.Empty;
        }

        private static List<string> SplitTopLevelArgs(string argsStr)
        {
            var result = new List<string>();
            int depth = 0;
            bool inStr = false;
            bool esc = false;
            int segStart = 0;
            for (int i = 0; i < argsStr.Length; i++)
            {
                char c = argsStr[i];
                if (inStr)
                {
                    if (esc) esc = false;
                    else if (c == '\\') esc = true;
                    else if (c == '"') inStr = false;
                }
                else
                {
                    if (c == '"') inStr = true;
                    else if (c == '(' || c == '[' || c == '{') depth++;
                    else if (c == ')' || c == ']' || c == '}') depth--;
                    else if (c == ',' && depth == 0)
                    {
                        result.Add(argsStr.Substring(segStart, i - segStart).Trim());
                        segStart = i + 1;
                    }
                }
            }
            if (segStart <= argsStr.Length)
            {
                string tail = argsStr.Substring(segStart).Trim();
                if (tail.Length > 0) result.Add(tail);
            }
            return result;
        }
    }
}
