using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using CoopSettingsSync.Net;

namespace CoopSettingsSync
{
    /// <summary>
    /// Reads the files the host put into the module's Settings folder, in any subfolder. Two kinds are known:
    /// ID.json as Mod Configuration Menu saves it, and FOLDER/config.xml as mods based on NoHarmony save it.
    /// </summary>
    internal static class SettingsFiles
    {
        /// <summary>Changes when a file is added, removed or saved.</summary>
        internal static string Stamp(string folder)
        {
            if (!Directory.Exists(folder)) return "";
            var text = new StringBuilder();
            foreach (string file in Files(folder))
            {
                var info = new FileInfo(file);
                text.Append(file.Substring(folder.Length)).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append('\n');
            }
            var personal = new FileInfo(Path.Combine(folder, Personal.FileName));
            if (personal.Exists) text.Append(personal.Length).Append('|').Append(personal.LastWriteTimeUtc.Ticks);
            return text.ToString();
        }

        internal static List<CssGroup> Read(string folder, Action<string> log)
        {
            var groups = new List<CssGroup>();
            if (!Directory.Exists(folder)) return groups;
            foreach (string file in Files(folder))
            {
                string shown = file.Substring(folder.Length).TrimStart('\\', '/');
                try
                {
                    bool json = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
                    string id = json ? Path.GetFileNameWithoutExtension(file) : Path.GetFileName(Path.GetDirectoryName(file));
                    List<KeyValuePair<string, string>> values = json ? Json.Read(File.ReadAllText(file)) : Xml(file);
                    string kind = json ? "mcm" : "nh";
                    if (groups.RemoveAll(g => g.Kind == kind && g.Id == id) > 0) log("WARNING: there are two files for " + id + ", the last one is used.");
                    groups.Add(new CssGroup { Kind = kind, Id = id, Keys = values.Select(v => v.Key).ToList(), Values = values.Select(v => v.Value).ToList() });
                    log(shown + ": " + values.Count + " settings.");
                }
                catch (Exception e) { log("ERROR: " + shown + " can't be read and is left out: " + e.Message); }
            }
            return groups;
        }

        private static IEnumerable<string> Files(string folder)
        {
            return Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || string.Equals(Path.GetFileName(f), "config.xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.Ordinal);
        }

        private static List<KeyValuePair<string, string>> Xml(string file)
        {
            var values = new List<KeyValuePair<string, string>>();
            using (XmlReader reader = XmlReader.Create(file))
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1 && reader.GetAttribute("value") != null)
                        values.Add(new KeyValuePair<string, string>(reader.Name, reader.GetAttribute("value")));
            return values;
        }
    }

    /// <summary>The top level of a JSON object. Lists and nested objects are skipped, no mod setting is one.</summary>
    internal sealed class Json
    {
        private readonly string _text;
        private int _at;

        private Json(string text) { _text = text; }

        internal static List<KeyValuePair<string, string>> Read(string text)
        {
            var json = new Json(text.TrimStart('\uFEFF'));
            var values = new List<KeyValuePair<string, string>>();
            json.Expect('{');
            if (json.Next() == '}') return values;
            while (true)
            {
                string key = json.Text();
                json.Expect(':');
                string value = json.Value();
                if (value != null) values.Add(new KeyValuePair<string, string>(key, value));
                char next = json.Next();
                json._at++;
                if (next == '}') return values;
                if (next != ',') throw json.Wrong();
            }
        }

        private FormatException Wrong() { return new FormatException("not valid JSON near character " + _at); }

        private char Next()
        {
            while (_at < _text.Length && char.IsWhiteSpace(_text[_at])) _at++;
            if (_at >= _text.Length) throw Wrong();
            return _text[_at];
        }

        private void Expect(char wanted)
        {
            if (Next() != wanted) throw Wrong();
            _at++;
        }

        private string Value()
        {
            char first = Next();
            if (first == '"') return Text();
            if (first == '{' || first == '[') { Skip(); return null; }
            int start = _at;
            while (_at < _text.Length && ",}] \t\r\n".IndexOf(_text[_at]) < 0) _at++;
            string word = _text.Substring(start, _at - start);
            double number;
            if (word == "null") return null;
            if (word == "true" || word == "false" || double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return word;
            throw Wrong();
        }

        private void Skip()
        {
            int depth = 0;
            do
            {
                char c = Next();
                if (c == '"') { Text(); continue; }
                if (c == '{' || c == '[') depth++;
                if (c == '}' || c == ']') depth--;
                _at++;
            }
            while (depth > 0);
        }

        private string Text()
        {
            Expect('"');
            var text = new StringBuilder();
            while (_at < _text.Length)
            {
                char c = _text[_at++];
                if (c == '"') return text.ToString();
                if (c != '\\') { text.Append(c); continue; }
                if (_at >= _text.Length) break;
                c = _text[_at++];
                if (c == 'u')
                {
                    if (_at + 4 > _text.Length) break;
                    text.Append((char)int.Parse(_text.Substring(_at, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    _at += 4;
                }
                else text.Append(c == 'n' ? '\n' : c == 't' ? '\t' : c == 'r' ? '\r' : c == 'b' ? '\b' : c == 'f' ? '\f' : c);
            }
            throw Wrong();
        }
    }
}
