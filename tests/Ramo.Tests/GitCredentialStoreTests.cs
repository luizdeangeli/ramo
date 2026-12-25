using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;

using SourceGit.Native;
using Xunit;

namespace Ramo.Tests
{
    /// <summary>
    ///     Usa um `secret-tool` de mentira, que guarda o segredo em um arquivo com o nome dos atributos e anota os argumentos.
    /// </summary>
    [SupportedOSPlatform("linux")]
    public class GitCredentialStoreTests
    {
        private const string FakeTool = """
            #!/bin/bash
            cd "$(dirname "$0")"
            printf '%s\n' "$*" >> chamadas
            action=$1; shift
            [[ "$1" == --label=* ]] && shift
            match() { # todos os atributos pedidos estão no nome do arquivo?
              local f=$1; shift
              while [ $# -gt 0 ]; do grep -qxF -- "$1=$2" "$f.attr" || return 1; shift 2; done
            }
            case $action in
              store) n=$(ls *.attr 2>/dev/null | wc -l); cat > "s$n"; while [ $# -gt 0 ]; do echo "$1=$2" >> "s$n.attr"; shift 2; done;;
              lookup) for a in *.attr; do [ -e "$a" ] || continue; f=${a%.attr}; if match "$f" "$@"; then cat "$f"; exit 0; fi; done; exit 1;;
              clear) for a in *.attr; do [ -e "$a" ] || continue; f=${a%.attr}; if match "$f" "$@"; then rm -f "$f" "$f.attr"; fi; done;;
            esac
            """;

        private static (GitCredentialStore Store, string Folder) New(GitSandbox box)
        {
            var folder = Path.Combine(box.Root, "chaveiro");
            Directory.CreateDirectory(folder);
            var tool = Path.Combine(folder, "secret-tool");
            GitSandbox.WriteScript(tool, $"{FakeTool}\n");
            return (new GitCredentialStore(tool), folder);
        }

        private static string Run(GitCredentialStore store, string action, string input)
        {
            var output = new StringWriter();
            store.Run(action, new StringReader(input), output);
            return output.ToString();
        }

        [Fact]
        public void GuardaDevolveEApaga()
        {
            using var box = new GitSandbox();
            var (store, folder) = New(box);

            Assert.Equal("", Run(store, "get", "protocol=https\nhost=exemplo.com\n\n"));

            Run(store, "store", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=sênha =com\\ símbolos\n\n");
            Assert.Equal("username=ana\npassword=sênha =com\\ símbolos\n", Run(store, "get", "protocol=https\nhost=exemplo.com\n\n"));
            Assert.Equal("username=ana\npassword=sênha =com\\ símbolos\n", Run(store, "get", "protocol=https\nhost=exemplo.com\nusername=ana\n"));

            // A senha nunca vai na linha de comando.
            Assert.DoesNotContain("símbolos", File.ReadAllText(Path.Combine(folder, "chamadas")));

            Run(store, "erase", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=sênha =com\\ símbolos\n\n");
            Assert.Equal("", Run(store, "get", "protocol=https\nhost=exemplo.com\n\n"));
        }

        [Fact]
        public void NaoMisturaContas()
        {
            using var box = new GitSandbox();
            var (store, _) = New(box);
            Run(store, "store", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=1\n\n");
            Run(store, "store", "protocol=https\nhost=exemplo.com\nusername=bruno\npassword=2\n\n");

            Assert.Equal("username=bruno\npassword=2\n", Run(store, "get", "protocol=https\nhost=exemplo.com\nusername=bruno\n\n"));
            Assert.Equal("", Run(store, "get", "protocol=https\nhost=exemplo.com\nusername=carla\n\n"));
            Assert.Equal("", Run(store, "get", "protocol=http\nhost=exemplo.com\n\n"));
            Assert.Equal("", Run(store, "get", "protocol=https\nhost=exemplo.com:8443\n\n"));
        }

        [Fact]
        public void NaoInsisteQuandoOChaveiroFalha()
        {
            using var box = new GitSandbox();
            var (store, folder) = New(box);
            GitSandbox.WriteScript(Path.Combine(folder, "secret-tool"), "#!/bin/bash\necho x >> \"$(dirname \"$0\")/chamadas\"\necho 'Timeout was reached' >&2\nexit 1\n");

            Run(store, "store", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=1\n\n");
            Assert.Single(File.ReadAllLines(Path.Combine(folder, "chamadas")));

            Assert.Equal("", Run(store, "get", "protocol=https\nhost=exemplo.com\n\n"));
            Assert.Equal(2, File.ReadAllLines(Path.Combine(folder, "chamadas")).Length);
        }

        [Fact]
        public void ChaveiroParadoNaoPrendeOGit()
        {
            using var box = new GitSandbox();
            var (_, folder) = New(box);
            var tool = Path.Combine(folder, "secret-tool");
            GitSandbox.WriteScript(tool, "#!/bin/bash\necho x >> \"$(dirname \"$0\")/chamadas\"\nsleep 30\n");

            var clock = Stopwatch.StartNew();
            var store = new GitCredentialStore(tool, TimeSpan.FromSeconds(1));
            Assert.Equal("", Run(store, "get", "protocol=https\nhost=exemplo.com\n\n"));
            Run(store, "store", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=1\n\n");
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
            Assert.Equal(2, File.ReadAllLines(Path.Combine(folder, "chamadas")).Length);
        }

        [Fact]
        public void SoApagaASenhaRecusada()
        {
            using var box = new GitSandbox();
            var (store, _) = New(box);
            Run(store, "store", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=certa\n\n");
            Run(store, "erase", "protocol=https\nhost=exemplo.com\nusername=ana\npassword=errada\n\n");
            Assert.Equal("username=ana\npassword=certa\n", Run(store, "get", "protocol=https\nhost=exemplo.com\n\n"));
        }

        [Theory]
        [InlineData("protocol=https\nusername=ana\npassword=1\n\n")]
        [InlineData("protocol=https\nhost=\nusername=ana\npassword=1\n\n")]
        [InlineData("protocol=https\nhost=exemplo.com\nusername=ana\npassword=1\npassword_expiry_utc=1893456000\n\n")]
        [InlineData("protocol=https\nhost=exemplo.com\nusername=ana\n\n")]
        [InlineData("")]
        public void NaoGuardaPedidoIncompletoOuTemporario(string input)
        {
            using var box = new GitSandbox();
            var (store, folder) = New(box);
            Run(store, "store", input);
            Assert.Empty(Directory.GetFiles(folder, "*.attr"));
        }
    }
}
