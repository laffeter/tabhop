using System;
using System.Text.RegularExpressions;

namespace Everytab.Core
{
    public static class Sites
    {
        private static readonly Regex Scheme = new Regex(@"^[a-z][a-z0-9+.-]*://", RegexOptions.IgnoreCase);

        /// <summary>
        /// The site in Chrome's address bar, such as "github.com". Chrome leaves out "https://" and
        /// "www.". "" for anything that is not a website, such as settings pages or typed words.
        /// </summary>
        public static string FromAddressBar(string text)
        {
            text = text.Trim();
            if (!Scheme.IsMatch(text))
            {
                int end = text.IndexOfAny(new[] { '/', '?', '#' });
                text = "https://" + (end < 0 ? text : text.Substring(0, end));
            }
            if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri)) return "";
            if (uri.Scheme != "http" && uri.Scheme != "https") return "";
            var host = uri.Host;
            if (host.IndexOf('.') < 0 && host != "localhost") return "";
            return host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? host.Substring(4) : host;
        }
    }
}
