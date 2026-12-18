using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;
using static Freeman.WorkshopProject;

namespace Freeman
{
    // This is the exchange format as well as the local save. No quaternion,
    // tracking origin or device path is required to reconstruct a v2 chart.
    internal static class WorkshopChart
    {
        internal const int MaxBytes = 16 * 1024 * 1024;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        public static WorkshopProject Read(string file, bool allowCrowdedDraft = false)
        {
            if (new FileInfo(file).Length > MaxBytes) throw new FormatException("谱面文件超过 16 MB");
            return Decode(File.ReadAllText(file, Utf8), allowCrowdedDraft);
        }

        static double Number(JObject obj, string key)
        {
            var token = obj[key];
            if (token == null || token.Type != JTokenType.Integer && token.Type != JTokenType.Float ||
                !double.IsFinite((double)token) || Math.Abs((double)token) > 1e7) throw new FormatException("无效数字 " + obj.Path + "." + key);
            return (double)token;
        }

        static string Text(JObject obj, string key)
        {
            if (obj[key]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string)obj[key]))
                throw new FormatException("缺少文字 " + key);
            return (string)obj[key];
        }

        static JObject Item(JToken token, params string[] allowed)
        {
            if (token is not JObject obj) throw new FormatException("需要对象 " + token.Path);
            foreach (var prop in obj.Properties())
                if (Array.IndexOf(allowed, prop.Name) < 0) throw new FormatException("未知字段 " + prop.Path);
            return obj;
        }

        static JArray Rows(JObject obj, string name, int limit)
        {
            if (obj[name] is not JArray rows || rows.Count > limit) throw new FormatException("列表无效 " + name);
            return rows;
        }

        static Vector2 Angles(JObject row) => new Vector2((float)Number(row, "x"), (float)Number(row, "y"));

        internal static WorkshopProject Decode(string json, bool allowCrowdedDraft = false)
        {
            using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None, MaxDepth = 12 };
            var root = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
            if (reader.Read()) throw new FormatException("谱面末尾有额外数据");
            if (Number(root, "version") != 2) throw new FormatException("不支持此谱面版本");
            Item(root, "version", "title", "audio", "start", "end", "height", "radius", "trail", "notes", "grid");
            var p = new WorkshopProject {
                title = Text(root, "title"), audio = Text(root, "audio"),
                start = Number(root, "start"), end = Number(root, "end"),
                sphere = new WorkshopSphere((float)Number(root, "height"), (float)Number(root, "radius"))
            };
            if (p.audio != "audio.wav" && p.audio != "audio.mp3" && p.audio != "audio.ogg")
                throw new FormatException("音频文件名无效");
            if (root["grid"] != null)
            {
                var grid = Item(root["grid"], "bpm", "offset", "division");
                p.bpm = Number(grid, "bpm");
                p.beatZero = Number(grid, "offset");
                double division = Number(grid, "division");
                if (p.bpm <= 0 || division != (int)division) throw new FormatException("节拍网格无效");
                p.division = (int)division;
            }
            foreach (var token in Rows(root, "trail", WorkshopSphere.MaxKeys))
            {
                var row = Item(token, "t", "x", "z", "o", "positionOnly");
                if (row["positionOnly"] != null && row["positionOnly"].Type != JTokenType.Boolean)
                    throw new FormatException("球心关键帧类型无效");
                p.sphere.Keys.Add(new WorkshopSphere.Key(Number(row, "t"),
                    new Vector3((float)Number(row, "x"), p.sphere.Height, (float)Number(row, "z")), (float)Number(row, "o"), (bool?)row["positionOnly"] ?? false));
            }
            foreach (var token in Rows(root, "notes", MaximumNotes))
            {
                var row = Item(token, "id", "type", "t", "x", "y", "swing", "hold", "parent");
                var n = new Note {
                    time = Number(row, "t"),
                    kind = Text(row, "type") switch {
                        "tap" => NoteKind.Tap, "flick" => NoteKind.Flick, "hold" => NoteKind.Hold,
                        _ => throw new FormatException("未知音符类型 " + row.Path)
                    }
                };
                if (row["id"] != null) n.id = Text(row, "id");
                if (row["parent"] != null)
                {
                    n.parent = Text(row, "parent");
                    if (row["x"] != null || row["y"] != null) throw new FormatException("附加音符由长条决定位置");
                }
                else n.angles = Angles(row);
                if (row["swing"] != null)
                {
                    if (n.kind == NoteKind.Tap) throw new FormatException("点击不能设置 swing");
                    n.flickHead = n.kind == NoteKind.Hold;
                    n.swing = (float)Number(row, "swing");
                }
                if (row["hold"] != null)
                {
                    if (n.kind != NoteKind.Hold) throw new FormatException("仅长条可设置 hold");
                    foreach (var node in Rows(row, "hold", MaximumPoints))
                    {
                        var point = Item(node, "t", "x", "y");
                        n.path.Add(new Point { time = Number(point, "t"), angles = Angles(point) });
                    }
                }
                p.notes.Add(n);
            }
            if (!allowCrowdedDraft && !p.FitsHands()) throw new FormatException(HandsFull);
            if (!p.Validate(600, allowCrowdedDraft: true)) throw new FormatException("请检查时间、球半径、角度和长条关联");
            p.Resolve();
            return p;
        }

        public static string Encode(WorkshopProject p, bool allowCrowdedDraft = false)
        {
            if (!p.Validate(600, allowCrowdedDraft)) throw new FormatException("无效的球面谱");
            var trail = new JArray();
            foreach (var k in p.sphere.Keys)
            {
                var key = new JObject { ["t"] = k.Time, ["x"] = k.Center.x, ["z"] = k.Center.z, ["o"] = k.Heading };
                if (k.PositionOnly) key["positionOnly"] = true;
                trail.Add(key);
            }
            var notes = new JArray();
            foreach (var n in p.notes)
            {
                var row = new JObject { ["id"] = n.id, ["type"] = n.kind.ToString().ToLowerInvariant(), ["t"] = n.time };
                if (!string.IsNullOrEmpty(n.parent)) row["parent"] = n.parent;
                else { row["x"] = n.angles.x; row["y"] = n.angles.y; }
                if (n.IsFlick) row["swing"] = n.swing;
                if (n.kind == NoteKind.Hold)
                {
                    var hold = new JArray();
                    foreach (var pt in n.path)
                        hold.Add(new JObject { ["t"] = pt.time, ["x"] = pt.angles.x, ["y"] = pt.angles.y });
                    row["hold"] = hold;
                }
                notes.Add(row);
            }
            var root = new JObject {
                ["version"] = 2, ["title"] = p.title, ["audio"] = p.audio,
                ["start"] = p.start, ["end"] = p.end, ["height"] = p.sphere.Height, ["radius"] = p.sphere.Radius,
                ["trail"] = trail, ["notes"] = notes
            };
            if (p.bpm > 0) root["grid"] = new JObject {
                ["bpm"] = p.bpm, ["offset"] = p.beatZero, ["division"] = p.division
            };
            var json = root.ToString(Formatting.Indented) + "\n";
            if (Utf8.GetByteCount(json) > MaxBytes) throw new FormatException("谱面文件超过 16 MB");
            return json;
        }
    }
}
