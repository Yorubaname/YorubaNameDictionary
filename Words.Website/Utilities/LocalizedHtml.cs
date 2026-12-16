using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;
using Microsoft.Extensions.Localization;

namespace Words.Website.Utilities
{
    /// <summary>
    /// Renders a translated sentence that holds links or emphasis. The resource text stays plain (translators never
    /// see HTML) and marks each piece of markup with <c>{0}</c>, <c>{1}</c>…; the view supplies that markup.
    /// </summary>
    public static partial class LocalizedHtml
    {
        [GeneratedRegex(@"\{(\d+)\}")]
        private static partial Regex Placeholder();

        /// <summary>
        /// HTML-encodes <paramref name="template"/>'s text and puts <c>args[n]</c>, unencoded, where <c>{n}</c> stands.
        /// </summary>
        /// <exception cref="FormatException">The template's placeholders are not exactly {0}…{args.Length - 1}.</exception>
        public static IHtmlContent Format(LocalizedString template, params IHtmlContent[] args)
        {
            string text = template.Value;
            MatchCollection matches = Placeholder().Matches(text);
            List<int> indices = matches.Select(m => int.Parse(m.Groups[1].Value)).Distinct().Order().ToList();
            if (indices.Count != args.Length || indices.Where((n, i) => n != i).Any())
            {
                throw new FormatException(
                    $"Resource '{template.Name}' has placeholders [{string.Join(", ", indices)}] but {args.Length} argument(s) were given.");
            }

            var html = new HtmlContentBuilder();
            int position = 0;
            foreach (Match match in matches)
            {
                html.Append(text[position..match.Index]);
                html.AppendHtml(args[int.Parse(match.Groups[1].Value)]);
                position = match.Index + match.Length;
            }
            html.Append(text[position..]);
            return html;
        }
    }
}
