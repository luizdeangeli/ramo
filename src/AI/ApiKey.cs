using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using SourceGit.Native;

namespace SourceGit.AI
{
    public enum ApiKeyStorage
    {
        EnvironmentVariable = 0,
        SystemKeychain,

        // Only read from the file of older versions. `ApiKeyManager` moves these keys to the keychain.
        PlainText,
    }

    public class ApiKey : ObservableObject
    {
        public string Service
        {
            get;
            set;
        } = string.Empty;

        public ApiKeyStorage Storage
        {
            get => _storage;
            set
            {
                if (SetProperty(ref _storage, value))
                    OnPropertyChanged(nameof(IsValidStorage));
            }
        }

        public string KeyToAccess
        {
            get => _keyToAccess;
            set => SetProperty(ref _keyToAccess, value);
        }

        [JsonIgnore]
        public bool IsValidStorage
        {
            get
            {
                if (_storage == ApiKeyStorage.SystemKeychain)
                    return Native.OS.Keychain != null;
                return true;
            }
        }

        /// <summary>
        ///     Throws if the key could not be saved, and it's still in this object.
        /// </summary>
        public async Task PrepareForSavingAsync(Native.OS.IKeychain keychain)
        {
            if (Storage == ApiKeyStorage.SystemKeychain)
            {
                // The keychain may ask the user to unlock it, so it can't be used from the UI thread.
                await Task.Run(() => keychain.StoreAndConfirm(Service, Brand.Name, KeyToAccess));
                KeyToAccess = string.Empty;
            }
        }

        public Task CleanupForRemoveAsync()
        {
            return Storage == ApiKeyStorage.SystemKeychain ?
                Task.Run(() => Native.OS.Keychain?.Erase(Service, Brand.Name)) :
                Task.CompletedTask;
        }

        public string GetRawApiKey()
        {
            if (_storage == ApiKeyStorage.PlainText)
                return _keyToAccess;

            if (_storage == ApiKeyStorage.EnvironmentVariable)
                return Environment.GetEnvironmentVariable(_keyToAccess);

            return Native.OS.Keychain?.Read(Service, Brand.Name) ?? string.Empty;
        }

        private ApiKeyStorage _storage = ApiKeyStorage.EnvironmentVariable;
        private string _keyToAccess = string.Empty;
    }

    public static class ApiKeyManager
    {
        private static readonly bool _canSave;

        static ApiKeyManager()
        {
            _canSave = true;
            _saveTo = Path.Combine(
                Native.OS.BasicDirectories.ConfigDir,
                "api_keys.json");

            if (File.Exists(_saveTo))
            {
                try
                {
                    _keys = JsonSerializer.Deserialize(File.ReadAllText(_saveTo), JsonCodeGen.Default.ListApiKey) ?? throw new JsonException();
                }
                catch
                {
                    _canSave = Models.SettingsFile.Preserve(_saveTo);
                    _keys = new List<ApiKey>();
                }
            }
            else
            {
                _keys = new List<ApiKey>();
            }
        }

        /// <summary>
        ///     Older versions could save the keys as plain text. Moves them to the keychain, which may take a while to answer.
        /// </summary>
        public static void MovePlainTextKeys()
        {
            if (_keys.Exists(k => k.Storage == ApiKeyStorage.PlainText) && MovePlainTextKeys(_keys, Native.OS.Keychain))
                Save();
        }

        /// <summary>
        ///     A key that can't be moved is left as it is, so that it's not lost. It's tried again the next time the app starts.
        /// </summary>
        public static bool MovePlainTextKeys(List<ApiKey> keys, Native.OS.IKeychain keychain)
        {
            var changed = false;
            foreach (var key in keys.FindAll(k => k.Storage == ApiKeyStorage.PlainText))
            {
                try
                {
                    if (!string.IsNullOrEmpty(key.KeyToAccess))
                    {
                        if (keychain == null)
                            continue;

                        keychain.Store(key.Service, Brand.Name, key.KeyToAccess);
                        if (!key.KeyToAccess.Equals(keychain.Read(key.Service, Brand.Name), StringComparison.Ordinal))
                            continue;
                    }

                    key.Storage = ApiKeyStorage.SystemKeychain;
                    key.KeyToAccess = string.Empty;
                    changed = true;
                }
                catch
                {
                    // The keychain is not available.
                }
            }

            return changed;
        }

        public static ApiKey Get(string service)
        {
            return _keys.Find(k => k.Service.Equals(service, StringComparison.Ordinal));
        }

        public static async Task AddOrUpdateAsync(ApiKey key)
        {
            await key.PrepareForSavingAsync(Native.OS.Keychain);

            var changed = true;
            var existed = false;
            foreach (var k in _keys)
            {
                if (k.Service.Equals(key.Service, StringComparison.Ordinal))
                {
                    if (k.Storage == key.Storage && k.KeyToAccess.Equals(key.KeyToAccess, StringComparison.Ordinal))
                    {
                        changed = false;
                    }
                    else
                    {
                        k.Storage = key.Storage;
                        k.KeyToAccess = key.KeyToAccess;
                    }

                    existed = true;
                    break;
                }
            }

            if (!existed)
                _keys.Add(key);

            if (changed)
                Save();
        }

        public static async Task RemoveAsync(string service)
        {
            var apiKey = _keys.Find(k => k.Service.Equals(service, StringComparison.Ordinal));
            if (apiKey == null)
                return;

            // Save first because `ApiKey.CleanupForRemoveAsync` may raise exception.
            _keys.Remove(apiKey);
            Save();

            await apiKey.CleanupForRemoveAsync();
        }

        private static void Save()
        {
            if (!_canSave)
                throw new InvalidOperationException(App.Text("SettingsFile.NotSaved", _saveTo));

            Models.SettingsFile.Write(_saveTo, JsonSerializer.Serialize(_keys, JsonCodeGen.Default.ListApiKey));
        }

        private static List<ApiKey> _keys = null;
        private static string _saveTo = string.Empty;
    }
}
