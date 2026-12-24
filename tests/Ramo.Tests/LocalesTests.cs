using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Xunit;

namespace Ramo.Tests
{
    public partial class LocalesTests
    {
        [GeneratedRegex(@"\{\d+[^}]*\}")]
        private static partial Regex Placeholder();

        [GeneratedRegex(@"(?:Dynamic|Static)Resource (Text\.[\w.]+)")]
        private static partial Regex UsedInViews();

        [GeneratedRegex(@"App\.Text\(""([\w.]+)""")]
        private static partial Regex UsedInCode();

        private static readonly string _source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src"));

        private static Dictionary<string, string> Read(string locale)
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            return XDocument.Load(Path.Combine(_source, "Resources", "Locales", $"{locale}.axaml"))
                .Descendants(x + "String")
                .Select(e => (Key: (string)e.Attribute(x + "Key")!, e.Value))
                .Where(e => e.Key.StartsWith("Text."))
                .ToDictionary(e => e.Key, e => e.Value); // Falha se houver chave repetida.
        }

        [Fact]
        public void PortuguesCompleto()
        {
            var en = Read("en_US");
            var pt = Read("pt_BR");

            Assert.Empty(en.Keys.Except(pt.Keys));
            Assert.Empty(pt.Keys.Except(en.Keys));

            foreach (var (key, text) in en)
            {
                var expected = Placeholder().Matches(text).Select(m => m.Value).Order();
                var actual = Placeholder().Matches(pt[key]).Select(m => m.Value).Order();
                Assert.True(expected.SequenceEqual(actual), $"{key}: os marcadores {{n}} são diferentes");
            }
        }

        [Fact]
        public void TextosUsadosExistem()
        {
            var en = Read("en_US");
            var missing = new List<string>();
            foreach (var folder in new[] { "AI", "Views", "ViewModels", "Models", "Commands", "Native", "Converters" })
            {
                foreach (var file in Directory.EnumerateFiles(Path.Combine(_source, folder), "*.*", SearchOption.AllDirectories))
                {
                    var text = File.ReadAllText(file);
                    var used = UsedInViews().Matches(text).Select(m => m.Groups[1].Value)
                        .Concat(UsedInCode().Matches(text).Select(m => $"Text.{m.Groups[1].Value}"));
                    missing.AddRange(used.Where(k => !en.ContainsKey(k)).Select(k => $"{Path.GetFileName(file)}: {k}"));
                }
            }

            Assert.Empty(missing);
        }

        private static string ThisFile([CallerFilePath] string path = "") => path;
    }
}
