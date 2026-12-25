using System;
using System.Collections.Generic;

namespace SourceGit.AI
{
    /// <summary>
    ///     Hands the changes to a service that asks for one file at a time, up to the same limits of the agents that receive
    ///     everything at once.
    /// </summary>
    public class DiffReader
    {
        public bool IsCut { get; private set; }

        /// <param name="used">Number of characters that were already sent.</param>
        public DiffReader(DiffPackage package, bool includeSensitive, int used)
        {
            _package = package;
            _includeSensitive = includeSensitive;
            _left = DiffPackage.MaxChars - used;
        }

        public bool TryRead(string path, out string text)
        {
            if (!_package.TryRead(path, _includeSensitive, out text))
                return false;

            // The whole conversation is sent again in each round, so there is no need to repeat it.
            if (_sent.Contains(text))
            {
                text = "[the changes of this file were already sent above]";
                return true;
            }

            if (_left <= 0)
            {
                IsCut = true;
                text = "[not included: the size limit was reached. Answer with what you already have]";
                return false;
            }

            _sent.Add(text);
            var max = Math.Min(_left, DiffPackage.MaxCharsPerFile);
            _left -= Math.Min(text.Length, max);
            if (text.Length > max)
            {
                IsCut = true;
                text = $"{text.Substring(0, max)}\n[the rest of this file was cut]";
            }

            return true;
        }

        private readonly DiffPackage _package;
        private readonly bool _includeSensitive;
        private readonly HashSet<string> _sent = [];
        private int _left;
    }
}
