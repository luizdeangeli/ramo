using System.Reflection;

namespace SourceGit
{
    /// <summary>
    ///     Identidade do produto. O nome vem de um único lugar: a propriedade Product do SourceGit.csproj.
    ///     O script build/scripts/package.ramo.sh lê a mesma propriedade.
    /// </summary>
    public static class Brand
    {
        /// <summary>Nome exibido e nome das pastas de dados.</summary>
        public static readonly string Name = typeof(Brand).Assembly.GetCustomAttribute<AssemblyProductAttribute>()!.Product;

        /// <summary>Identificador em minúsculas: WM_CLASS, trava de instância única, chaveiro e pacote.</summary>
        public static readonly string Id = Name.ToLowerInvariant().Replace(' ', '-');

        /// <summary>Página das versões publicadas. O aplicativo só avisa que há versão nova, não baixa nem instala nada.</summary>
        public const string ReleasesUrl = "https://github.com/luizdeangeli/ramo/releases/latest";

        /// <summary>Dados da última versão publicada (JSON), consultados pelo aviso de versão nova.</summary>
        public const string ReleasesApi = "https://api.github.com/repos/luizdeangeli/ramo/releases/latest";

        /// <summary>Projeto do qual este é derivado (licença MIT, crédito obrigatório).</summary>
        public const string UpstreamName = "SourceGit";
        public const string UpstreamUrl = "https://github.com/sourcegit-org/sourcegit";
    }
}
