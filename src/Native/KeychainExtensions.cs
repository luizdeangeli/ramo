using System;

namespace SourceGit.Native
{
    public static class KeychainExtensions
    {
        /// <summary>
        ///     Reads the secret back before accepting it. On failure, tries to put the previous one back and throws.
        /// </summary>
        public static void StoreAndConfirm(this OS.IKeychain keychain, string host, string username, string password)
        {
            if (keychain == null)
                throw new InvalidOperationException(App.Text("HostingAccount.NoKeychain"));

            var previous = keychain.Read(host, username);
            Exception error = null;
            try
            {
                keychain.Store(host, username, password);
                if (password.Equals(keychain.Read(host, username), StringComparison.Ordinal))
                    return;
            }
            catch (Exception e)
            {
                // It may have been stored before the failure.
                error = e;
            }

            try
            {
                if (string.IsNullOrEmpty(previous))
                    keychain.Erase(host, username);
                else
                    keychain.Store(host, username, previous);
            }
            catch (Exception)
            {
                // The error below already tells that it was not saved.
            }

            throw new InvalidOperationException(App.Text("Keychain.NotConfirmed"), error);
        }
    }
}
