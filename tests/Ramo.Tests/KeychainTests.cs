using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Threading.Tasks;

using SourceGit.AI;
using SourceGit.Native;
using Xunit;

namespace Ramo.Tests
{
    [SupportedOSPlatform("linux")]
    public class KeychainTests
    {
        [Fact]
        public void GuardaSemExporOSegredo()
        {
            using var box = new GitSandbox();
            var tool = Tool(box, """
                cd "$(dirname "$0")"; echo "$*" >> chamadas
                case $1 in store) cat > valor;; lookup) [ -e valor ] || exit 1; cat valor;; clear) rm valor;; esac
                """);
            var keychain = new SecretTool(tool);

            Assert.Equal("", keychain.Read("https://a", "ana maria"));
            keychain.StoreAndConfirm("https://a", "ana maria", "sênha \"x\" \\");
            Assert.Equal("sênha \"x\" \\", keychain.Read("https://a", "ana maria"));
            keychain.Erase("https://a", "ana maria");
            Assert.Equal("", keychain.Read("https://a", "ana maria"));

            var calls = File.ReadAllText(Path.Combine(box.Root, "chamadas"));
            Assert.Contains("account ana maria", calls);
            Assert.DoesNotContain("sênha", calls);
        }

        [Fact]
        public void NaoEsperaParaSempre()
        {
            using var box = new GitSandbox();
            var clock = Stopwatch.StartNew();
            Assert.Throws<TimeoutException>(() => new SecretTool(Tool(box, "sleep 30"), 1).Read("a", "b"));
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
        }

        [Fact]
        public void SaidaGrandeNaoTrava()
        {
            using var box = new GitSandbox();
            var tool = Tool(box, "head -c 300000 /dev/zero | tr '\\0' e >&2; head -c 300000 /dev/zero | tr '\\0' s; exit 2");
            var error = Assert.Throws<Exception>(() => new SecretTool(tool, 20).Read("a", "b"));
            Assert.Contains("code 2", error.Message);
        }

        [Fact]
        public async Task ChaveSoSaiDaMemoriaDepoisDeConfirmada()
        {
            var keychain = new FakeKeychain() { Value = "antiga" };
            var key = new ApiKey() { Service = "https://a", Storage = ApiKeyStorage.SystemKeychain, KeyToAccess = "nova" };

            // O chaveiro aceita, mas guarda outra coisa.
            keychain.Corrupt = "nova";
            await Assert.ThrowsAsync<InvalidOperationException>(() => key.PrepareForSavingAsync(keychain));
            Assert.Equal(("nova", "antiga"), (key.KeyToAccess, keychain.Value));

            await Assert.ThrowsAsync<InvalidOperationException>(() => key.PrepareForSavingAsync(null));
            Assert.Equal("nova", key.KeyToAccess);

            keychain.Corrupt = null;
            await key.PrepareForSavingAsync(keychain);
            Assert.Equal(("", "nova"), (key.KeyToAccess, keychain.Value));
        }

        [Fact]
        public async Task AChaveNaoViraNomeDeVariavel()
        {
            var key = new ApiKey() { Service = "https://a", Storage = ApiKeyStorage.SystemKeychain, KeyToAccess = "chave-ficticia" };
            key.SwitchStorage(ApiKeyStorage.EnvironmentVariable);
            Assert.Equal("", key.KeyToAccess);
            key.KeyToAccess = "MINHA_CHAVE";
            key.SwitchStorage(ApiKeyStorage.EnvironmentVariable);
            await key.PrepareForSavingAsync(null);

            // Voltar atrás não perde o que foi digitado.
            key.SwitchStorage(ApiKeyStorage.SystemKeychain);
            Assert.Equal("chave-ficticia", key.KeyToAccess);

            foreach (var typed in new[] { "", "sk-ficticia-123", "ghp_" + new string('a', 36), "1A", "A B", "A\n" })
            {
                key = new ApiKey() { Service = "https://a", KeyToAccess = typed };
                var error = await Assert.ThrowsAsync<InvalidOperationException>(() => key.PrepareForSavingAsync(null));
                Assert.Contains("EditApiKey.InvalidVariable", error.Message);
            }
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void ErroNoChaveiroMantemOValorAnterior(bool failOnStore, bool failOnRead)
        {
            foreach (var previous in new[] { "antiga", "" })
            {
                var keychain = new FakeKeychain() { Value = previous, FailAfterStore = failOnStore, FailOnReadBack = failOnRead };
                var error = Assert.Throws<InvalidOperationException>(() => keychain.StoreAndConfirm("a", "b", "nova"));
                Assert.IsType<TimeoutException>(error.InnerException);
                Assert.Equal(previous, keychain.Value);
            }
        }

        private static string Tool(GitSandbox box, string script)
        {
            var file = Path.Combine(box.Root, "secret-tool");
            GitSandbox.WriteScript(file, $"#!/bin/bash\n{script}\n");
            return file;
        }

        private sealed class FakeKeychain : OS.IKeychain
        {
            public string Value { get; set; } = "";
            public string Corrupt { get; set; }

            public bool FailAfterStore { get; set; }
            public bool FailOnReadBack { get; set; }

            public void Store(string host, string username, string password)
            {
                Value = password == Corrupt ? "outra" : password;
                if (FailAfterStore && password == "nova")
                    throw new TimeoutException();
            }

            public string Read(string host, string username) => FailOnReadBack && Value == "nova" ? throw new TimeoutException() : Value;
            public void Erase(string host, string username) => Value = "";
        }
    }
}
