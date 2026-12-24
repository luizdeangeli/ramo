using System.Threading.Tasks;

using SourceGit.Commands;
using SourceGit.Models;
using Xunit;

namespace Ramo.Tests
{
    public class CredentialsTests
    {
        [Theory]
        [InlineData("Username for 'https://github.com': ", false)]
        [InlineData("Are you sure you want to continue connecting (yes/no/[fingerprint])? ", false)]
        [InlineData("Password for 'https://ana@github.com': ", true)]
        [InlineData("Enter passphrase for key '/home/ana/.ssh/id_ed25519': ", true)]
        // Perguntas enviadas pelo servidor SSH
        [InlineData("Username's password: ", true)]
        [InlineData("username password: ", true)]
        [InlineData("(ana@host) Verification code: ", true)]
        public void EscondeOQueESegredo(string prompt, bool expected)
        {
            Assert.Equal(expected, AskpassPrompt.IsSecret(prompt));
        }

        [Fact]
        public async Task ASenhaNaoVaiParaOLogNemParaOAviso()
        {
            using var box = new GitSandbox();
            var log = new TextLog();
            var command = new Command
            {
                WorkingDirectory = box.Root,
                Context = box.Root,
                Args = "ls-remote https://ana:segredo@127.0.0.1:1/a.git",
                AllowPrompt = false,
                Log = log,
            };

            Assert.False(await command.ExecAsync());
            Assert.Contains("ls-remote https://ana@127.0.0.1:1/a.git", log.Text);
            Assert.DoesNotContain("segredo", log.Text);
            Assert.DoesNotContain("segredo", Assert.Single(box.Errors));
        }

        [Fact]
        public void LeOsAjudantesConfigurados()
        {
            Assert.Equal(["store"], CredentialHelper.Parse("credential.helper store\n"));
            Assert.Equal(
                ["cache --timeout 60", "!/usr/bin/gh auth git-credential (https://github.com)"],
                CredentialHelper.Parse("credential.helper cache --timeout 60\ncredential.https://github.com.helper \ncredential.https://github.com.helper !/usr/bin/gh auth git-credential\n"));

            // Um valor vazio descarta os anteriores.
            Assert.Equal(["libsecret"], CredentialHelper.Parse("credential.helper store\ncredential.helper \ncredential.helper libsecret\n"));
            Assert.Empty(CredentialHelper.Parse(string.Empty));
        }

        private sealed class TextLog : ICommandLog
        {
            public string Text { get; private set; } = string.Empty;

            public void AppendLine(string line)
            {
                Text += line + "\n";
            }
        }

        [Fact]
        public async Task NaoListaOAjudantePassadoPeloAplicativo()
        {
            using var box = new GitSandbox();
            var repo = box.Init("repo");
            Assert.Empty(await new Config(repo).GetCredentialHelpersAsync());

            box.Run(repo, "config credential.helper store");
            Assert.Equal(["store"], await new Config(repo).GetCredentialHelpersAsync());
        }
    }
}
