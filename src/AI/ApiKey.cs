using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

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

        public void PrepareForSaving()
        {
            if (Storage == ApiKeyStorage.SystemKeychain)
            {
                Native.OS.Keychain?.Store(Service, Brand.Name, KeyToAccess);
                KeyToAccess = string.Empty;
            }
        }

        public void CleanupForRemove()
        {
            if (Storage == ApiKeyStorage.SystemKeychain)
                Native.OS.Keychain?.Erase(Service, Brand.Name);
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
        static ApiKeyManager()
        {
            _saveTo = Path.Combine(
                Native.OS.BasicDirectories.ConfigDir,
                "api_keys.json");

            if (File.Exists(_saveTo))
            {
                try
                {
                    _keys = JsonSerializer.Deserialize(File.ReadAllText(_saveTo), JsonCodeGen.Default.ListApiKey);
                }
                catch
                {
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

        public static void AddOrUpdate(ApiKey key)
        {
            key.PrepareForSaving();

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

        public static void Remove(string service)
        {
            var apiKey = _keys.Find(k => k.Service.Equals(service, StringComparison.Ordinal));
            if (apiKey == null)
                return;

            // Save first because `ApiKey.CleanupForRemove` may raise exception.
            _keys.Remove(apiKey);
            Save();

            apiKey.CleanupForRemove();
        }

        private static void Save()
        {
            var content = JsonSerializer.Serialize(_keys, JsonCodeGen.Default.ListApiKey);
            var tmpfile = $"{_saveTo}.tmp";
            File.WriteAllText(tmpfile, content);
            File.Move(tmpfile, _saveTo, true);
        }

        private static List<ApiKey> _keys = null;
        private static string _saveTo = string.Empty;
    }
}
