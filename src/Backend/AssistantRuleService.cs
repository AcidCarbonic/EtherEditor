using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace EtherEditorNative.Backend
{
    public class AssistantRule
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Badge { get; set; }
        public string BadgeColor { get; set; }
        public bool IsEnabled { get; set; }
        public string RuleType { get; set; } // "TemplateParam", "LinePattern", "Regex", "UniversalProse"
        public string TemplateName { get; set; } // e.g. "Character Story*", "Quote*", "*"
        public string ParamNames { get; set; } // e.g. "text*, story*, quote*, lore*, desc*, effect*"
        public string Pattern { get; set; } // For LinePattern or Regex
        public string SimplifiedPattern { get; set; } // Human-readable pattern e.g. "== {nội dung} =="
        public string ExtractTarget { get; set; } // "Value" (default: |param = [Value]) or "Key" (e.g. |[Key] = cameo, |[Key])
        public bool IsSystemRule { get; set; } // Built-in rules

        public AssistantRule()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "Quy tắc mới";
            Badge = "📖 Văn bản";
            BadgeColor = "#a78bfa";
            IsEnabled = true;
            RuleType = "TemplateParam";
            TemplateName = "*";
            ParamNames = "text*";
            Pattern = "";
            SimplifiedPattern = "";
            ExtractTarget = "Value";
            IsSystemRule = false;
        }
    }

    public class TemplateTracker
    {
        private readonly Stack<string> _stack = new Stack<string>();

        public string CurrentTemplate
        {
            get { return _stack.Count > 0 ? _stack.Peek() : null; }
        }

        public void Reset()
        {
            _stack.Clear();
        }

        public void TrackLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (line.IndexOf("{{", StringComparison.Ordinal) < 0 && line.IndexOf("}}", StringComparison.Ordinal) < 0) return;
            string tr = line.Trim();

            var openMatches = Regex.Matches(tr, @"\{\{\s*([A-Za-z0-9 _\-\/]+)");
            int closeCount = Regex.Matches(tr, @"\}\}").Count;

            if (openMatches.Count > 0)
            {
                int netOpens = openMatches.Count - closeCount;
                if (netOpens > 0)
                {
                    string tmpl = openMatches[openMatches.Count - 1].Groups[1].Value.Trim();
                    _stack.Push(tmpl);
                }
                else if (netOpens < 0)
                {
                    int toPop = -netOpens;
                    for (int c = 0; c < toPop && _stack.Count > 0; c++)
                    {
                        _stack.Pop();
                    }
                }
            }
            else if (closeCount > 0)
            {
                for (int c = 0; c < closeCount && _stack.Count > 0; c++)
                {
                    _stack.Pop();
                }
            }
        }
    }

    public class AssistantRuleConfig
    {
        public bool EnableUniversalProse { get; set; }
        public int UniversalMinLength { get; set; }
        public List<AssistantRule> Rules { get; set; }
        public List<string> ExcludedTemplates { get; set; }

        public AssistantRuleConfig()
        {
            EnableUniversalProse = false;
            UniversalMinLength = 25;
            Rules = new List<AssistantRule>();
            ExcludedTemplates = AssistantRuleService.GetDefaultExcludedTemplates();
        }
    }

    public class AssistantRuleService
    {
        private static AssistantRuleService _instance;
        private static readonly object _lock = new object();

        public static AssistantRuleService Instance
        {
            get
            {
                if (_instance == null)
                {
                    lock (_lock)
                    {
                        if (_instance == null)
                        {
                            _instance = new AssistantRuleService();
                        }
                    }
                }
                return _instance;
            }
        }

        private readonly string _configFilePath;
        private AssistantRuleConfig _config;

        public AssistantRuleConfig Config
        {
            get
            {
                if (_config == null) LoadRules();
                return _config;
            }
        }

        public AssistantRuleService()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string dataDir = Path.Combine(baseDir, "data");
            if (!Directory.Exists(dataDir))
            {
                try { Directory.CreateDirectory(dataDir); } catch { }
            }
            _configFilePath = Path.Combine(dataDir, "assistant_rules.json");
            LoadRules();
        }

        public static List<string> GetDefaultExcludedTemplates()
        {
            return new List<string>
            {
                "A",
                "VO",
                "Audio",
                "Sound",
                "PlayAudio",
                "*.ogg",
                ".ogg"
            };
        }

        public void LoadRules()
        {
            try
            {
                if (File.Exists(_configFilePath))
                {
                    string json = File.ReadAllText(_configFilePath, Encoding.UTF8);
                    if (json.StartsWith("\uFEFF")) json = json.Substring(1);
                    var serializer = new JavaScriptSerializer();
                    _config = serializer.Deserialize<AssistantRuleConfig>(json);
                    if (_config != null)
                    {
                        if (_config.ExcludedTemplates == null || _config.ExcludedTemplates.Count == 0)
                        {
                            _config.ExcludedTemplates = GetDefaultExcludedTemplates();
                            SaveRules();
                        }
                        else
                        {
                            // Loại bỏ Character Story và Story nếu còn sót trong danh sách loại trừ cũ
                            int removed = _config.ExcludedTemplates.RemoveAll(x => 
                                string.Equals(x, "Character Story", StringComparison.OrdinalIgnoreCase) || 
                                string.Equals(x, "Story", StringComparison.OrdinalIgnoreCase));
                            if (removed > 0)
                            {
                                SaveRules();
                            }
                        }
                        if (_config.Rules != null && _config.Rules.Count > 0)
                        {
                            // Tự động bổ sung quy tắc Bước làm / Mục tiêu nhiệm vụ nếu cấu hình cũ chưa có
                            var existingSteps = _config.Rules.Find(r => r.Id == "rule_steps");
                            if (existingSteps == null)
                            {
                                _config.Rules.Insert(1, new AssistantRule
                                {
                                    Id = "rule_steps",
                                    Name = "Mẫu dòng: # {mục tiêu}",
                                    Badge = "Mục tiêu",
                                    BadgeColor = "#10b981",
                                    IsEnabled = true,
                                    RuleType = "Regex",
                                    TemplateName = "",
                                    Pattern = @"^[:\s]*(?<prefix>#+[*#]*)\s*(?<content>[^#*].*)$",
                                    SimplifiedPattern = "# {mục tiêu}",
                                    ExtractTarget = "Value",
                                    IsSystemRule = true
                                });
                                SaveRules();
                            }
                            else if (existingSteps.Pattern == @"^[:\s]*(?<prefix>[#*]+)\s*(?<content>[^#*].*)$")
                            {
                                existingSteps.Pattern = @"^[:\s]*(?<prefix>#+[*#]*)\s*(?<content>[^#*].*)$";
                                SaveRules();
                            }

                            // Loại bỏ triệt để quy tắc Văn bản thường / Chú thích cốt truyện khỏi tab Tự Động theo yêu cầu
                            int removedNotes = _config.Rules.RemoveAll(r => r.Id == "rule_story_note" || r.Badge == "Văn bản thường");
                            // Chuyển phần thưởng (rewards) sang tab Bản mẫu, không để trong tab Tự động
                            int removedRewards = _config.Rules.RemoveAll(r => r.Id == "rule_rewards");
                            if (removedNotes > 0 || removedRewards > 0)
                            {
                                SaveRules();
                            }

                            // Cập nhật huy hiệu Lời thoại cho rule_dialogue nếu vẫn mang huy hiệu Mẫu dòng
                            var rDlg = _config.Rules.Find(r => r.Id == "rule_dialogue");
                            if (rDlg != null && (rDlg.Badge == "Mẫu dòng" || string.IsNullOrEmpty(rDlg.Badge)))
                            {
                                rDlg.Badge = "Lời thoại";
                                rDlg.BadgeColor = "#818cf8";
                                SaveRules();
                            }

                            // Tự động bổ sung quy tắc bản mẫu dạng khóa mặc định nếu cấu hình cũ chưa có
                            if (!_config.Rules.Exists(r => r.Id == "rule_missions" || "Key".Equals(r.ExtractTarget, StringComparison.OrdinalIgnoreCase)))
                            {
                                _config.Rules.Add(new AssistantRule
                                {
                                    Id = "rule_missions",
                                    Name = "Nhiệm vụ & Sự kiện (Tên mục trong {{Missions and Events}})",
                                    Badge = "Khóa mẫu",
                                    BadgeColor = "#2dd4bf",
                                    IsEnabled = true,
                                    RuleType = "TemplateParam",
                                    TemplateName = "Missions and Events*, Quests*",
                                    ParamNames = "*",
                                    ExtractTarget = "Key",
                                    Pattern = "",
                                    SimplifiedPattern = "",
                                    IsSystemRule = true
                                });
                                SaveRules();
                            }

                            // Cập nhật huy hiệu Bản mẫu cho rule_rewards nếu mang huy hiệu rewards cũ
                            var rRewards = _config.Rules.Find(r => r.Id == "rule_rewards" || r.Badge == "rewards");
                            if (rRewards != null && (rRewards.Badge == "rewards" || string.IsNullOrEmpty(rRewards.Badge)))
                            {
                                rRewards.Badge = "Bản mẫu";
                                rRewards.BadgeColor = "#a78bfa";
                                SaveRules();
                            }

                            // Tự động bổ sung quy tắc phần thưởng / vật phẩm nếu cấu hình cũ chưa có
                            if (!_config.Rules.Exists(r => r.Id == "rule_rewards"))
                            {
                                _config.Rules.Add(new AssistantRule
                                {
                                    Id = "rule_rewards",
                                    Name = "Bản mẫu: Phần thưởng (rewards)",
                                    Badge = "Bản mẫu",
                                    BadgeColor = "#a78bfa",
                                    IsEnabled = true,
                                    RuleType = "TemplateParam",
                                    TemplateName = "*",
                                    ParamNames = "reward*, item*, drop*",
                                    ExtractTarget = "Value",
                                    Pattern = "",
                                    SimplifiedPattern = "{phần thưởng}",
                                    IsSystemRule = false
                                });
                                SaveRules();
                            }

                            foreach (var r in _config.Rules)
                            {
                                string bCol;
                                r.Badge = DetectRuleCategory(r, out bCol);
                                r.BadgeColor = bCol;
                                if (string.IsNullOrWhiteSpace(r.SimplifiedPattern) || r.SimplifiedPattern.StartsWith("^"))
                                {
                                    r.SimplifiedPattern = EstimateSimplifiedPattern(r);
                                }
                            }
                            return;
                        }
                    }
                }
            }
            catch { }

            // Fallback to default presets
            ResetToDefaults();
        }

        public static string FormatCleanParams(string paramNames, int maxCount = 2)
        {
            if (string.IsNullOrWhiteSpace(paramNames)) return "";
            var rawParts = paramNames.Split(new[] { ',', ';', '|', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            var cleanList = new List<string>();
            foreach (var p in rawParts)
            {
                string c = p.Trim().TrimStart('|').TrimEnd('*').Trim();
                if (string.IsNullOrEmpty(c)) continue;
                if (c.Equals("description", StringComparison.OrdinalIgnoreCase) && cleanList.Contains("desc")) continue;
                if (!cleanList.Contains(c))
                {
                    cleanList.Add(c);
                    if (cleanList.Count >= maxCount) break;
                }
            }
            return string.Join(", ", cleanList.ToArray());
        }

        public static string DetectRuleCategory(AssistantRule rule, out string badgeColor)
        {
            if (rule == null)
            {
                badgeColor = "#38bdf8";
                return "Mẫu dòng";
            }

            string rType = (rule.RuleType ?? "").Trim();
            string name = (rule.Name ?? "").ToLowerInvariant();
            string pattern = (rule.Pattern ?? "").Trim();
            string pLower = pattern.ToLowerInvariant();
            string simp = (rule.SimplifiedPattern ?? "").ToLowerInvariant();

            // 1. Phân loại Bản mẫu
            if (rType.Equals("TemplateParam", StringComparison.OrdinalIgnoreCase) || 
                !string.IsNullOrEmpty(rule.TemplateName) || 
                name.Contains("trong {{") || name.Contains("bản mẫu") || name.Contains("template"))
            {
                if ("Key".Equals(rule.ExtractTarget, StringComparison.OrdinalIgnoreCase))
                {
                    badgeColor = "#2dd4bf"; // Xanh ngọc / Mint
                    return "Khóa mẫu";
                }
                badgeColor = "#a78bfa"; // Tím
                return "Bản mẫu";
            }

            // 2. Tự phân loại từ Regex:
            if (pLower.Contains("={2,}") || pLower.StartsWith("^=") || simp.Contains("==") || 
                name.Contains("tiêu đề bài viết") || name.Contains("header"))
            {
                badgeColor = "#f472b6"; // Hồng
                return "Tiêu đề";
            }

            if (pLower.Contains("[#*]+") || simp.StartsWith("#") || simp.StartsWith("*") || 
                simp.Contains("{mục tiêu}") || simp.Contains("{bước}") || 
                name.Contains("mục tiêu") || name.Contains("bước") || name.Contains("step"))
            {
                badgeColor = "#10b981"; // Xanh ngọc lục bảo
                return "Mục tiêu";
            }


            // Lời thoại nhân vật
            if (pattern == "Dialogue" || simp.Contains("{lời thoại}") || simp.Contains("{thoại}") || 
                name.Contains("lời thoại") || name.Contains("hội thoại") || name.Contains("dialogue"))
            {
                badgeColor = "#818cf8"; // Lam tím / Indigo
                return "Lời thoại";
            }

            // 3. Mẫu dòng khác
            badgeColor = "#38bdf8"; // Xanh dương
            return "Mẫu dòng";
        }

        public void SaveRules()
        {
            try
            {
                if (_config == null) return;
                var serializer = new JavaScriptSerializer();
                string json = serializer.Serialize(_config);
                File.WriteAllText(_configFilePath, json, Encoding.UTF8);
            }
            catch { }
        }

        public void ResetToDefaults()
        {
            _config = new AssistantRuleConfig
            {
                EnableUniversalProse = false,
                UniversalMinLength = 25,
                ExcludedTemplates = GetDefaultExcludedTemplates(),
                Rules = new List<AssistantRule>
                {
                    new AssistantRule
                    {
                        Id = "rule_header",
                        Name = "Mẫu dòng: == {tiêu đề} ==",
                        Badge = "Tiêu đề",
                        BadgeColor = "#f472b6",
                        IsEnabled = true,
                        RuleType = "Regex",
                        TemplateName = "",
                        Pattern = @"^={2,}\s*(.*?)\s*={2,}$",
                        SimplifiedPattern = "== {tiêu đề} ==",
                        IsSystemRule = true
                    },
                    new AssistantRule
                    {
                        Id = "rule_steps",
                        Name = "Mẫu dòng: # {mục tiêu}",
                        Badge = "Mục tiêu",
                        BadgeColor = "#10b981",
                        IsEnabled = true,
                        RuleType = "Regex",
                        TemplateName = "",
                        Pattern = @"^[:\s]*(?<prefix>#+[*#]*)\s*(?<content>[^#*].*)$",
                        SimplifiedPattern = "# {mục tiêu}",
                        ExtractTarget = "Value",
                        IsSystemRule = true
                    },
                    new AssistantRule
                    {
                        Id = "rule_battle",
                        Name = "Mẫu dòng: '''{đợt}:''' {nội dung}",
                        Badge = "Mẫu dòng",
                        BadgeColor = "#38bdf8",
                        IsEnabled = true,
                        RuleType = "Regex",
                        TemplateName = "",
                        Pattern = @"^(?<head>[:*#\s]*(?:'''|''""|'""|'''""|""'|''|"")[^':\n\r""“”]+:?(?:'''|""''|""'''|""'|'""|''|"")(?::)?)(?:\s+(?<template>\{\{.*\}\}))?$",
                        SimplifiedPattern = "'''{đợt}:''' {nội dung}",
                        IsSystemRule = true
                    },
                    new AssistantRule
                    {
                        Id = "rule_dialogue",
                        Name = "Mẫu dòng: :'''{tên}:''' {lời thoại}",
                        Badge = "Lời thoại",
                        BadgeColor = "#818cf8",
                        IsEnabled = true,
                        RuleType = "LinePattern",
                        TemplateName = "",
                        Pattern = "Dialogue",
                        SimplifiedPattern = ":'''{tên}:''' {lời thoại}",
                        IsSystemRule = true
                    },
                    new AssistantRule
                    {
                        Id = "rule_story",
                        Name = "Bản mẫu: Character Story*",
                        Badge = "Bản mẫu",
                        BadgeColor = "#a78bfa",
                        IsEnabled = true,
                        RuleType = "TemplateParam",
                        TemplateName = "Character Story*, Story*, Lore*",
                        ParamNames = "text*, story*, quote*, lore*",
                        IsSystemRule = false
                    },
                    new AssistantRule
                    {
                        Id = "rule_quote",
                        Name = "Bản mẫu: Quote*",
                        Badge = "Bản mẫu",
                        BadgeColor = "#a78bfa",
                        IsEnabled = true,
                        RuleType = "TemplateParam",
                        TemplateName = "Quote*, Character Quote*",
                        ParamNames = "text*, quote*",
                        IsSystemRule = false
                    },
                    new AssistantRule
                    {
                        Id = "rule_desc",
                        Name = "Bản mẫu: Skill*",
                        Badge = "Bản mẫu",
                        BadgeColor = "#a78bfa",
                        IsEnabled = true,
                        RuleType = "TemplateParam",
                        TemplateName = "Skill*, Trace*, Talent*, Combat*, Eidolon*, Relic*, Light Cone*",
                        ParamNames = "desc*, description*, effect*, detail*, summary*",
                        ExtractTarget = "Value",
                        IsSystemRule = false
                    },
                    new AssistantRule
                    {
                        Id = "rule_missions",
                        Name = "Bản mẫu: Missions and Events*",
                        Badge = "Khóa mẫu",
                        BadgeColor = "#2dd4bf",
                        IsEnabled = true,
                        RuleType = "TemplateParam",
                        TemplateName = "Missions and Events*, Quests*",
                        ParamNames = "*",
                        ExtractTarget = "Key",
                        IsSystemRule = false
                    }
                }
            };
            SaveRules();
        }

        public bool IsTemplateExcluded(string templateName, string inner = null)
        {
            string tName = (templateName ?? "").Replace('_', ' ').Trim();
            if (Regex.IsMatch(tName, @"^VO\s*/|\bNavbox\b", RegexOptions.IgnoreCase))
            {
                return true;
            }

            if (Config == null || Config.ExcludedTemplates == null || Config.ExcludedTemplates.Count == 0)
            {
                return false;
            }

            string fullInner = (inner ?? "").Trim();

            for (int i = 0; i < Config.ExcludedTemplates.Count; i++)
            {
                string rawPat = Config.ExcludedTemplates[i];
                if (string.IsNullOrWhiteSpace(rawPat)) continue;
                string pat = rawPat.Trim();

                // 1. File extension or pattern with dot, e.g. *.ogg, .ogg
                if (pat.StartsWith("*.") || pat.StartsWith("."))
                {
                    string ext = pat.TrimStart('*');
                    if (tName.IndexOf(ext, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                    if (!string.IsNullOrEmpty(fullInner) && fullInner.IndexOf(ext, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        return true;
                    }
                }
                else if (pat.StartsWith("*") && pat.EndsWith("*") && pat.Length > 2)
                {
                    string sub = pat.Substring(1, pat.Length - 2);
                    if (tName.IndexOf(sub, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                }
                else if (pat.EndsWith("*"))
                {
                    string prefix = pat.TrimEnd('*');
                    if (tName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (pat.StartsWith("*"))
                {
                    string suffix = pat.TrimStart('*');
                    if (tName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
                }
                else
                {
                    // Exact template name match
                    if (string.Equals(tName, pat, StringComparison.OrdinalIgnoreCase)) return true;
                }
            }

            return false;
        }

        public static bool IsParamNameMatch(string key, string patternList)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(patternList)) return false;
            var patterns = patternList.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var p in patterns)
            {
                string pat = p.Trim();
                if (string.IsNullOrEmpty(pat)) continue;
                if (pat.EndsWith("*"))
                {
                    string prefix = pat.TrimEnd('*');
                    if (key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (pat.StartsWith("*"))
                {
                    string suffix = pat.TrimStart('*');
                    if (key.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return true;
                }
                else if (key.Equals(pat, StringComparison.OrdinalIgnoreCase) || key.StartsWith(pat, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static bool IsTemplateNameMatch(string templateName, string patternList)
        {
            if (string.IsNullOrEmpty(patternList) || patternList == "*") return true;
            if (string.IsNullOrEmpty(templateName)) return false;
            string normTemplate = templateName.Replace('_', ' ').Trim();
            return IsParamNameMatch(normTemplate, patternList);
        }

        public static bool IsLikelyProseText(string text, int minLength = 25)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Length < minLength) return false;

            string[] words = text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length < 3) return false;

            if (text.Contains("<br") || text.Contains("\"") || text.Contains("''") ||
                text.Contains(".") || text.Contains(",") || text.Contains("!") || text.Contains("?") ||
                text.Contains("&mdash;") || text.Contains("—") || text.Contains("…"))
            {
                return true;
            }

            return text.Length >= 45 && words.Length >= 5;
        }

        public static string EstimateSimplifiedPattern(AssistantRule rule)
        {
            if (rule == null) return "";

            // 1. If SimplifiedPattern is already set and is human-friendly (not a raw regex)
            if (!string.IsNullOrWhiteSpace(rule.SimplifiedPattern))
            {
                string simp = rule.SimplifiedPattern.Trim();
                if (!simp.StartsWith("^") && !simp.Contains(@"(?<") && !simp.Contains(@"(?:"))
                {
                    return simp;
                }
            }

            // 2. Recognized standard rules by Id, Pattern, or Name
            string pat = (rule.Pattern ?? "").Trim();
            string id = (rule.Id ?? "").ToLowerInvariant();
            string name = (rule.Name ?? "").Trim();

            if (id == "rule_header" || pat.Contains("={2,}") || pat.StartsWith("^="))
            {
                return "== {tiêu đề} ==";
            }

            if (id == "rule_steps" || pat.Contains(@"(?<prefix>[#*]+)") || name.IndexOf("mục tiêu", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("bước", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "# {mục tiêu}";
            }


            if (id == "rule_battle" || pat.Contains("(?<head>") || name.IndexOf("Battle", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("đợt", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "'''{đợt}:''' {nội dung}";
            }

            if (id == "rule_dialogue" || pat == "Dialogue" || pat.Contains("'{3,}") || name.IndexOf("thoại", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return ":'''{tên}:''' {lời thoại}";
            }

            // 3. If rule name starts with "Mẫu dòng: "
            if (name.StartsWith("Mẫu dòng:", StringComparison.OrdinalIgnoreCase))
            {
                string fromName = name.Substring("Mẫu dòng:".Length).Trim();
                if (!string.IsNullOrEmpty(fromName) && !fromName.StartsWith("^") && !fromName.Contains(@"(?<"))
                {
                    return fromName;
                }
            }

            // 4. If it's a regex, attempt to un-regex into a simplified human-readable pattern
            if (!string.IsNullOrEmpty(pat))
            {
                string converted = pat;
                if (converted.StartsWith("^")) converted = converted.Substring(1);
                if (converted.EndsWith("$")) converted = converted.Substring(0, converted.Length - 1);

                converted = converted.Replace(@"(?<content>.*?)", "{nội dung}");
                converted = converted.Replace(@"(?<content>.*)", "{nội dung}");
                converted = converted.Replace(@"(?<text>.*?)", "{nội dung}");
                converted = converted.Replace(@"(?<text>.*)", "{nội dung}");
                converted = converted.Replace(@"(?<title>.*?)", "{tiêu đề}");
                converted = converted.Replace(@"(?<title>.*)", "{tiêu đề}");
                converted = converted.Replace(@"(?<head>.*?)", "{tiêu đề}");
                converted = converted.Replace(@"(?<head>.*)", "{tiêu đề}");
                converted = converted.Replace(@"(?<name>.*?)", "{tên}");
                converted = converted.Replace(@"(?<name>.*)", "{tên}");
                converted = converted.Replace(@"(.*?)", "{nội dung}");
                converted = converted.Replace(@"(.*)", "{nội dung}");
                converted = converted.Replace(@"={2,}", "==");
                converted = converted.Replace(@"'{3,}", "'''");
                converted = converted.Replace(@"\s*", " ");
                converted = converted.Replace(@"\s+", " ");
                try { converted = Regex.Unescape(converted); } catch { }

                // If it still contains complex regex tokens, fall back to clean placeholder
                if (converted.Contains("(?") || converted.Contains("[^") || converted.Contains(@"\d"))
                {
                    return "{nội dung}";
                }
                return converted.Trim();
            }

            return "{nội dung}";
        }

        public static string BuildRegexFromPattern(string patternTemplate)
        {
            if (string.IsNullOrWhiteSpace(patternTemplate)) return "";
            string trimmed = patternTemplate.Trim();

            // 1. Wiki header shortcut (e.g. == {tiêu đề} == or == {nội dung} == or ==)
            if (trimmed.Contains("==") && (trimmed.Contains("{tiêu đề}") || trimmed.Contains("{nội dung}") || trimmed.Contains("{title}")))
            {
                return @"^={2,}\s*(.*?)\s*={2,}$";
            }

            // 1b. Steps / Objectives shortcut (e.g. # {mục tiêu} or # {nội dung} or #* {mục tiêu} or #{mục tiêu})
            if ((trimmed.StartsWith("#") || trimmed.StartsWith("*")) && (trimmed.Contains("{mục tiêu}") || trimmed.Contains("{bước}") || trimmed.Contains("{nội dung}") || trimmed.Contains("{content}")))
            {
                return @"^[:\s]*(?<prefix>[#*]+)\s*(?<content>[^#*].*)$";
            }

            // 2. Battle wave pattern shortcut (e.g. '''{đợt}:''' {nội dung} or '''{đợt}''')
            if (trimmed.Contains("{đợt}") || (trimmed.Contains("'''") && (trimmed.IndexOf("battle", StringComparison.OrdinalIgnoreCase) >= 0 || trimmed.IndexOf("đợt", StringComparison.OrdinalIgnoreCase) >= 0)))
            {
                return @"^(?<head>[:*#\s]*(?:'''|''""|'""|'''""|""'|''|"")[^':\n\r""“”]+:?(?:'''|""''|""'''|""'|'""|''|"")(?::)?)(?:\s+(?<template>\{\{.*\}\}))?$";
            }

            // 3. Dialogue pattern shortcut (e.g. :'''{tên}:''' {lời thoại} or :'''{tên}''')
            if ((trimmed.StartsWith(":") || trimmed.StartsWith(":'''")) && trimmed.Contains("{tên}") && trimmed.Contains("'''"))
            {
                return "Dialogue";
            }

            // If it already looks like a raw regex (e.g. starts with ^ and contains complex regex tokens)
            if (trimmed.StartsWith("^") && (trimmed.EndsWith("$") || trimmed.Contains(@"(?")))
            {
                return trimmed;
            }

            var regexPlaceholder = new Regex(@"\{(?<key>[^}]+)\}");
            var sb = new StringBuilder();
            sb.Append("^");

            int lastIdx = 0;
            var matches = regexPlaceholder.Matches(trimmed);
            if (matches.Count > 0)
            {
                foreach (Match m in matches)
                {
                    if (m.Index > lastIdx)
                    {
                        string literal = trimmed.Substring(lastIdx, m.Index - lastIdx);
                        sb.Append(EscapePatternLiteral(literal));
                    }

                    string key = m.Groups["key"].Value.Trim().ToLowerInvariant();
                    if (key == "tên" || key == "name" || key == "speaker")
                    {
                        sb.Append(@"(?<name>.*?)");
                    }
                    else if (key == "tiêu đề" || key == "title" || key == "head" || key == "đợt" || key == "wave")
                    {
                        sb.Append(@"(?<title>.*?)");
                    }
                    else
                    {
                        sb.Append(@"(?<content>.*?)");
                    }

                    lastIdx = m.Index + m.Length;
                }

                if (lastIdx < trimmed.Length)
                {
                    string literal = trimmed.Substring(lastIdx);
                    sb.Append(EscapePatternLiteral(literal));
                }
            }
            else
            {
                sb.Append(EscapePatternWithWildcards(trimmed));
            }

            sb.Append("$");

            string res = sb.ToString();
            if (res.EndsWith(@"(?<content>.*?)$"))
            {
                res = res.Substring(0, res.Length - 18) + @"(?<content>.*)$";
            }
            return res;
        }

        private static string EscapePatternLiteral(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string escaped = Regex.Escape(text);
            escaped = escaped.Replace(@"\ ", @"\s*");
            escaped = escaped.Replace("'''", "'{3,}");
            return escaped;
        }

        private static string EscapePatternWithWildcards(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var parts = text.Split('*');
            var sb = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                if (i > 0) sb.Append(@"(?<content>.*?)");
                sb.Append(EscapePatternLiteral(parts[i]));
            }
            return sb.ToString();
        }

        public static bool TestRuleMatch(string pattern, string testLine, out string extracted)
        {
            extracted = "";
            if (string.IsNullOrWhiteSpace(pattern) || string.IsNullOrEmpty(testLine)) return false;
            try
            {
                var m = Regex.Match(testLine.Trim(), pattern, RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    if (m.Groups["content"].Success && !string.IsNullOrEmpty(m.Groups["content"].Value))
                    {
                        extracted = m.Groups["content"].Value.Trim();
                    }
                    else if (m.Groups["text"].Success && !string.IsNullOrEmpty(m.Groups["text"].Value))
                    {
                        extracted = m.Groups["text"].Value.Trim();
                    }
                    else if (m.Groups.Count > 1 && !string.IsNullOrEmpty(m.Groups[1].Value))
                    {
                        extracted = m.Groups[1].Value.Trim();
                    }
                    else
                    {
                        extracted = testLine.Trim();
                    }
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static readonly Dictionary<string, Regex> _compiledRegexCache = new Dictionary<string, Regex>(StringComparer.Ordinal);
        private static readonly object _regexCacheLock = new object();

        private static Regex GetCompiledRegex(string pattern, RegexOptions options = RegexOptions.IgnoreCase)
        {
            if (string.IsNullOrEmpty(pattern)) return null;
            string key = ((int)options) + ":" + pattern;
            lock (_regexCacheLock)
            {
                Regex r;
                if (!_compiledRegexCache.TryGetValue(key, out r))
                {
                    try
                    {
                        r = new Regex(pattern, options | RegexOptions.Compiled);
                        _compiledRegexCache[key] = r;
                    }
                    catch
                    {
                        return null;
                    }
                }
                return r;
            }
        }

        private static readonly Regex _rxDialogueDelimiter = new Regex(@"^\{\{\s*[Dd]ialogue\s+(?:start|end)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex _rxInlineTemplate = new Regex(@"^\{\{\s*(?<tmpl>[A-Za-z0-9 _\-\/]+?)(?:\||\s|$)", RegexOptions.Compiled);
        private static readonly Regex _rxTemplateParam = new Regex(@"^\|\s*(?<key>[^=]+?)\s*=\s*(?<val>.+)$", RegexOptions.Compiled);
        private static readonly Regex _rxBattleHead = new Regex(@"(?:Battle|Wave|Round|Phase|Stage|Turn|Level|Challenge|Đợt|Trận|Giai\s*đoạn|Vòng|Tầng)\s*\d*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public bool MatchLine(string rawLine, out string extractedContent, out AssistantRule matchedRule, string currentTemplate = null)
        {
            extractedContent = rawLine;
            matchedRule = null;
            if (string.IsNullOrWhiteSpace(rawLine)) return false;
            string tr = rawLine.Trim();

            // 0. Bỏ qua nếu đang nằm trong một bản mẫu thuộc danh sách loại trừ (ví dụ Navbox, Infobox...)
            if (!string.IsNullOrEmpty(currentTemplate) && IsTemplateExcluded(currentTemplate))
            {
                return false;
            }

            // Skip dialogue delimiters
            if (tr.StartsWith("{{", StringComparison.Ordinal) && tr.IndexOf("ialogue", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (_rxDialogueDelimiter.IsMatch(tr))
                {
                    return false;
                }
            }

            // Bỏ qua nếu toàn bộ dòng CHỈ LÀ một bản mẫu độc lập nằm trong danh sách loại trừ (ví dụ cả dòng chỉ có: {{A|...}} hoặc {{Navbox...}})
            // Tránh loại nhầm câu thoại có kèm audio ở đầu (:::{{A|...}} '''Nhân vật:''' Lời thoại)
            if (tr.StartsWith("{{", StringComparison.Ordinal) && tr.EndsWith("}}", StringComparison.Ordinal))
            {
                var tm = _rxInlineTemplate.Match(tr);
                if (tm.Success)
                {
                    string singleTmpl = tm.Groups["tmpl"].Value.Trim();
                    if (IsTemplateExcluded(singleTmpl, tr))
                    {
                        return false;
                    }
                }
            }

            bool isPipeLine = tr.Length > 0 && tr[0] == '|';
            bool hasParsedParam = false;
            string paramKey = null;
            string paramVal = null;

            // 1. Check user-configured / system rules in list
            var rules = Config.Rules;
            if (rules != null)
            {
                foreach (var rule in rules)
                {
                    if (!rule.IsEnabled) continue;

                    if (rule.RuleType == "TemplateParam")
                    {
                        if (!isPipeLine) continue;

                        // Match Template Name if rule specifies one
                        if (!string.IsNullOrEmpty(rule.TemplateName) && rule.TemplateName != "*")
                        {
                            if (string.IsNullOrEmpty(currentTemplate) || !IsTemplateNameMatch(currentTemplate, rule.TemplateName))
                            {
                                continue;
                            }
                        }

                        // KIỂU 1: BẢN MẪU DẠNG KHÓA / DANH SÁCH (ExtractTarget == "Key")
                        // ví dụ: {{Missions and Events}}
                        // |Homeward Journey, Never Look Back Upon the Path (không dấu =)
                        // |Hero, Honor That Crimson Call = illusion (tên nhiệm vụ trước dấu =)
                        if ("Key".Equals(rule.ExtractTarget, StringComparison.OrdinalIgnoreCase))
                        {
                            string itemText = tr.TrimStart('|').Trim();
                            if (string.IsNullOrWhiteSpace(itemText)) continue;

                            int eqIdx = itemText.IndexOf('=');
                            string keyName = eqIdx >= 0 ? itemText.Substring(0, eqIdx).Trim() : itemText;
                            if (string.IsNullOrWhiteSpace(keyName)) continue;

                            // Bỏ qua nếu là đóng thẻ, chú thích, hoặc tên file âm thanh thuần túy (.ogg)
                            if (keyName.Equals("}}") || keyName.StartsWith("<!--") || keyName.EndsWith(".ogg", StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            // Nếu quy tắc có chỉ định lọc tên tham số cụ thể (khác *):
                            if (!string.IsNullOrEmpty(rule.ParamNames) && rule.ParamNames != "*" && !IsParamNameMatch(keyName, rule.ParamNames))
                            {
                                continue;
                            }

                            extractedContent = keyName;
                            matchedRule = rule;
                            return true;
                        }

                        // KIỂU 2: BẢN MẪU THAM SỐ THƯỜNG (ExtractTarget == "Value" hoặc mặc định)
                        if (!hasParsedParam)
                        {
                            hasParsedParam = true;
                            var m = _rxTemplateParam.Match(tr);
                            if (m.Success)
                            {
                                paramKey = m.Groups["key"].Value.Trim();
                                paramVal = m.Groups["val"].Value.Trim();
                            }
                        }

                        if (paramKey != null && IsParamNameMatch(paramKey, rule.ParamNames) && !string.IsNullOrWhiteSpace(paramVal))
                        {
                            string trimmedVal = paramVal.Trim();

                            // Chỉ bỏ qua nếu TOÀN BỘ giá trị chỉ là một file âm thanh đơn thuần (.ogg) hoặc bản mẫu âm thanh đứng một mình
                            // (Không loại cả câu nếu câu văn chỉ chứa tag âm thanh inline bên trong)
                            bool isPureAudioValue = Regex.IsMatch(trimmedVal, @"^(?:\{\{\s*(?:A|VO|Vo|Audio|Sound|PlayAudio)\b[^\}]*\}\}|[^|\s{}]+\.ogg)$", RegexOptions.IgnoreCase);
                            if (isPureAudioValue)
                            {
                                continue;
                            }

                            string val = paramVal;
                            if (val.EndsWith("}}") && !val.Contains("{{"))
                            {
                                val = val.Substring(0, val.Length - 2).Trim();
                            }
                            extractedContent = val;
                            matchedRule = rule;
                            return true;
                        }
                    }
                    else if ((rule.RuleType == "LinePattern" && rule.Id == "rule_dialogue") ||
                             rule.Pattern == "Dialogue" ||
                             (rule.SimplifiedPattern != null && rule.SimplifiedPattern.Contains("{tên}") && rule.SimplifiedPattern.Contains("'''")))
                    {
                        if (isPipeLine) continue;

                        // 1. Thử kiểm tra qua hàm gốc
                        bool isDlg = EtherEditorNative.Views.TranslateView.IsDialogueLine(tr);

                        // 2. Nếu không khớp (do có {{A|...}}, {{VO|...}}, hoặc {{DIcon|...}} chèn ở đầu dòng)
                        if (!isDlg)
                        {
                            // Tạm thời bóc bỏ các template {{...}} ở đầu dòng để lộ ra phần thoại thật
                            string stripped = Regex.Replace(tr, @"^([:*#\s]*)(?:(?:\{\{[^}]+\}\}|<!--.*?-->)\s*)+", "$1");

                            isDlg = EtherEditorNative.Views.TranslateView.IsDialogueLine(stripped)
                                 || Regex.IsMatch(stripped, @"^(?:[:*#]+\s*(?:'''|''"")[^':\n\r""]+|[:*#\s]*(?:'''|''"")[^':\n\r""]*:(?:'''|''"")\s*).+")
                                 || Regex.IsMatch(tr, @"^[:*#\s]*\{\{DIcon(?:\|[^}]+)?\}\}\s*.+");
                        }

                        if (isDlg)
                        {
                            // Bỏ qua nếu là chú thích cốt truyện trong ngoặc đơn (ví dụ ;(If...), :(Sau khi...))
                            // Những dòng này là văn bản thường, KHÔNG đưa vào tab Tự Động!
                            if (Regex.IsMatch(tr, @"^[:;*#\s]*\([^)]{2,}\)\s*$"))
                            {
                                continue;
                            }

                            extractedContent = rawLine;
                            matchedRule = rule;
                            return true;
                        }
                    }
                    else if (rule.RuleType == "Regex" && !string.IsNullOrEmpty(rule.Pattern))
                    {
                        try
                        {
                            var rx = GetCompiledRegex(rule.Pattern);
                            var m = rx != null ? rx.Match(tr) : Regex.Match(tr, rule.Pattern, RegexOptions.IgnoreCase);
                            if (m.Success)
                            {
                                if (rule.Id == "rule_steps" || (rule.SimplifiedPattern != null && (rule.SimplifiedPattern.Contains("{mục tiêu}") || rule.SimplifiedPattern.Contains("{bước}"))))
                                {
                                    if (tr.StartsWith("#REDIRECT", StringComparison.OrdinalIgnoreCase))
                                    {
                                        continue;
                                    }
                                    if (m.Groups["content"].Success && !string.IsNullOrWhiteSpace(m.Groups["content"].Value))
                                    {
                                        extractedContent = m.Groups["content"].Value.Trim();
                                        matchedRule = rule;
                                        return true;
                                    }
                                }
                                else if (rule.Id == "rule_battle")
                                {
                                    if (_rxBattleHead.IsMatch(m.Groups["head"].Value))
                                    {
                                        extractedContent = m.Groups["head"].Value.Trim();
                                        matchedRule = rule;
                                        return true;
                                    }
                                    continue;
                                }
                                else if (rule.Id == "rule_header")
                                {
                                    if (tr.StartsWith("==") && tr.EndsWith("=="))
                                    {
                                        extractedContent = rawLine;
                                        matchedRule = rule;
                                        return true;
                                    }
                                }
                                else
                                {
                                    if (m.Groups["content"].Success && !string.IsNullOrEmpty(m.Groups["content"].Value))
                                    {
                                        extractedContent = m.Groups["content"].Value.Trim();
                                    }
                                    else if (m.Groups["text"].Success && !string.IsNullOrEmpty(m.Groups["text"].Value))
                                    {
                                        extractedContent = m.Groups["text"].Value.Trim();
                                    }
                                    else if (m.Groups.Count > 1 && !string.IsNullOrEmpty(m.Groups[1].Value))
                                    {
                                        extractedContent = m.Groups[1].Value.Trim();
                                    }
                                    else
                                    {
                                        extractedContent = rawLine;
                                    }
                                    matchedRule = rule;
                                    return true;
                                }
                            }
                        }
                        catch { }
                    }
                }
            }

            // Universal prose guessing is disabled by default to prevent vague automatic matches
            if (Config.EnableUniversalProse)
            {
                var m = Regex.Match(tr, @"^\|\s*(?<key>[^=]+?)\s*=\s*(?<val>.+)$");
                if (m.Success)
                {
                    string key = m.Groups["key"].Value.Trim();
                    string val = m.Groups["val"].Value.Trim();

                    if (!Regex.IsMatch(key, @"^(?:image|file|icon|sound|audio|id|rarity|color|width|height|align|class|style|type|element)$", RegexOptions.IgnoreCase))
                    {
                        if (IsLikelyProseText(val, Config.UniversalMinLength))
                        {
                            extractedContent = val;
                            matchedRule = new AssistantRule
                            {
                                Id = "rule_universal_prose",
                                Name = "Văn bản tự động (" + key + ")",
                                Badge = "📖 Đoạn văn",
                                BadgeColor = "#34d399",
                                IsEnabled = true,
                                RuleType = "UniversalProse"
                            };
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        public string TestRuleMatch(AssistantRule testRule, string sampleLine, string sampleTemplate = null)
        {
            if (testRule == null || string.IsNullOrWhiteSpace(sampleLine)) return "Vui lòng nhập dòng mẫu thử nghiệm.";
            string tr = sampleLine.Trim();

            if (testRule.RuleType == "TemplateParam")
            {
                if (string.IsNullOrEmpty(sampleTemplate))
                {
                    var tm = Regex.Match(tr, @"^\{\{\s*(?<tmpl>[A-Za-z0-9 _\-\/]+?)(?:\||\s|$)");
                    if (tm.Success) sampleTemplate = tm.Groups["tmpl"].Value.Trim();
                }

                if (!string.IsNullOrEmpty(testRule.TemplateName) && testRule.TemplateName != "*")
                {
                    if (string.IsNullOrEmpty(sampleTemplate))
                    {
                        return string.Format("⚠️ Cần kiểm tra theo bản mẫu \"{0}\". Hãy nhập tên bản mẫu ở ô Bản mẫu.", testRule.TemplateName);
                    }
                    if (!IsTemplateNameMatch(sampleTemplate, testRule.TemplateName))
                    {
                        return string.Format("❌ Không khớp: Bản mẫu \"{0}\" không khớp với cấu hình \"{1}\"", sampleTemplate, testRule.TemplateName);
                    }
                }

                var m = Regex.Match(tr, @"^\|\s*(?<key>[^=]+?)\s*=\s*(?<val>.+)$");
                if (!m.Success)
                {
                    return "❌ Không khớp: Dòng không có cấu trúc tham số |tên_biến = giá_trị";
                }
                string key = m.Groups["key"].Value.Trim();
                string val = m.Groups["val"].Value.Trim();
                if (!IsParamNameMatch(key, testRule.ParamNames))
                {
                    return string.Format("❌ Không khớp: Tên biến \"{0}\" không nằm trong mẫu \"{1}\"", key, testRule.ParamNames);
                }
                return string.Format("✓ Khớp thành công! (Bản mẫu: {0}, Biến: {1})\nNội dung trích xuất: \"{2}\"",
                    string.IsNullOrEmpty(sampleTemplate) ? "(Bất kỳ)" : sampleTemplate, key, val);
            }
            else if (testRule.RuleType == "Regex")
            {
                if (string.IsNullOrWhiteSpace(testRule.Pattern)) return "❌ Vui lòng nhập biểu thức Regex";
                try
                {
                    var m = Regex.Match(tr, testRule.Pattern, RegexOptions.IgnoreCase);
                    if (!m.Success) return "❌ Không khớp với biểu thức Regex";
                    string ext = m.Groups.Count > 1 && !string.IsNullOrEmpty(m.Groups[1].Value) ? m.Groups[1].Value.Trim() : tr;
                    return string.Format("✓ Khớp Regex thành công!\nNội dung trích xuất: \"{0}\"", ext);
                }
                catch (Exception ex)
                {
                    return "❌ Lỗi cú pháp Regex: " + ex.Message;
                }
            }
            else
            {
                return "✓ Quy tắc chung.";
            }
        }
    }
}
