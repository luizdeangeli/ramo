using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using Avalonia.Automation;
using Avalonia.Controls;

using SourceGit.Views;

using Xunit;

namespace Ramo.Tests
{
    public class AccessibilityTests
    {
        private static readonly HashSet<string> _buttons =
            ["Button", "ToggleButton", "RepeatButton", "DropDownButton", "SplitButton", "CheckBox", "RadioButton", "ToggleSwitch", "CopyButton"];

        [Fact]
        public void TodoBotaoTemNome()
        {
            var unnamed = new List<string>();
            var total = 0;

            foreach (var file in Directory.GetFiles(SourceFolder(), "*.axaml", SearchOption.AllDirectories))
            {
                foreach (var button in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants().Where(x => _buttons.Contains(x.Name.LocalName)))
                {
                    total++;
                    if (!HasName(button))
                        unnamed.Add($"{Path.GetFileName(file)}:{((System.Xml.IXmlLineInfo)button).LineNumber}");
                }
            }

            Assert.True(total > 300, $"Só {total} botões");
            Assert.Empty(unnamed);

            static bool HasName(XElement button)
            {
                string Attr(string name) => button.Attributes().FirstOrDefault(x => x.Name.LocalName == name)?.Value ?? string.Empty;

                if (new[] { "Content", "ToolTip.Tip", "AutomationProperties.Name" }.Any(x => Attr(x).Length > 0))
                    return true;

                // Partes das barras de rolagem, botões que só existem pelo atalho e os da confirmação, cujo texto vem do código.
                if (Regex.IsMatch(Attr("Name"), "^PART_(Line|Page)|^Btn(Yes|No)$") || Attr("Width") == "0" || Attr("Opacity") == "0")
                    return true;

                // A dica com texto e atalho não serve: o nome precisa ser informado.
                return button.Elements().Where(x => !x.Name.LocalName.Contains('.') || x.Name.LocalName.EndsWith(".Content"))
                    .SelectMany(x => x.DescendantsAndSelf()).Any(x => x.Name.LocalName is "TextBlock" or "Run");
            }
        }

        [Fact]
        public void ONomeVemDoTextoOuDaDica()
        {
            var icon = new Button() { Content = new Border() };
            ToolTip.SetTip(icon, "Limpar");
            Assert.Equal("Limpar", NameOf(icon));

            // Acompanha a troca de idioma.
            ToolTip.SetTip(icon, "Clear");
            Assert.Equal("Clear", AutomationProperties.GetName(icon));

            var panel = new StackPanel();
            panel.Children.Add(new TextBlock() { Text = "2" });
            panel.Children.Add(new TextBlock() { Text = "Commit" });
            var toolbar = new Button() { Content = panel };
            ToolTip.SetTip(toolbar, "Ctrl+Shift+C");
            Assert.Equal("Commit", NameOf(toolbar));

            var named = new Button() { Content = new Border() };
            AutomationProperties.SetName(named, "Próprio");
            ToolTip.SetTip(named, "Dica");
            Assert.Equal("Próprio", NameOf(named));

            static string NameOf(Button button)
            {
                AccessibleName.Apply(button);
                return AutomationProperties.GetName(button);
            }
        }

        [Fact]
        public void DescartarUmTrechoNaoUsaOAtalhoDaComparacaoExterna()
        {
            var views = Path.Combine(SourceFolder(), "Views");
            Assert.Contains("\"Ctrl+D\"", File.ReadAllText(Path.Combine(views, "DiffView.axaml.cs")));

            // A tecla e a dica no botão têm de ser a mesma.
            Assert.Contains("BtnDiscardChunk.HotKey = KeyGesture.Parse($\"{syscmd}+Shift+D\")", File.ReadAllText(Path.Combine(views, "TextDiffView.axaml.cs")));
            var tip = File.ReadAllText(Path.Combine(views, "TextDiffView.axaml"));
            Assert.Contains("Ctrl+Shift+D", tip);
            Assert.DoesNotContain("Ctrl+D", tip);
        }

        private static string SourceFolder([CallerFilePath] string file = "")
        {
            return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", "..", "src"));
        }
    }
}
