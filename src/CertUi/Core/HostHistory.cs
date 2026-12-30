using System;
using System.Collections.Generic;

namespace CertUi.Core
{
    public static class HostHistory
    {
        public const int MaxItems = 15;

        public static List<string> Normalize(IEnumerable<string> items)
        {
            var result = new List<string>();
            if (items == null)
            {
                return result;
            }
            foreach (string raw in items)
            {
                if (raw == null)
                {
                    continue;
                }
                string text = raw.Trim();
                if (text.Length == 0)
                {
                    continue;
                }
                if (Contains(result, text))
                {
                    continue;
                }
                result.Add(text);
                if (result.Count >= MaxItems)
                {
                    break;
                }
            }
            return result;
        }

        public static void Remember(IList<string> history, string entry)
        {
            if (history == null || entry == null)
            {
                return;
            }
            string text = entry.Trim();
            if (text.Length == 0)
            {
                return;
            }
            RemoveIgnoreCase(history, text);
            history.Insert(0, text);
            while (history.Count > MaxItems)
            {
                history.RemoveAt(history.Count - 1);
            }
        }

        private static bool Contains(IList<string> list, string text)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], text, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static void RemoveIgnoreCase(IList<string> list, string text)
        {
            for (int i = list.Count - 1; i >= 0; i--)
            {
                if (string.Equals(list[i], text, StringComparison.OrdinalIgnoreCase))
                {
                    list.RemoveAt(i);
                }
            }
        }
    }
}
