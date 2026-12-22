using System.Text.RegularExpressions;

namespace TreasureChest.Source.Helpers;

public static partial class GogHtmlMarkupConverter
{
    public static string ConvertGogHtmlToPango(string html)
    {
        var text = html;
        
        text = HtmlRemoveImgTags().Replace(text, string.Empty);
        text = HtmlRemoveVideoTags().Replace(text, string.Empty);
        text = HtmlRemoveSourceTags().Replace(text, string.Empty);
        text = HtmlRemoveClosureVideoTags().Replace(text, string.Empty);
        text = HtmlRemoveHrTags().Replace(text, string.Empty);
        text = BrToNewLine().Replace(text, "\n");
        text = ParagraphBreakToNewLine().Replace(text, "\n\n");
        text = RemainingParagraphTags().Replace(text, string.Empty);
        text = ListItemToBullet().Replace(text, "\n• ");
        text = ListContainersAndClosures().Replace(text, string.Empty);
        text = StrongToBold().Replace(text, "<$1b>");
        text = EmToItalic().Replace(text, "<$1i>");
        text = CleanAnchorTags().Replace(text, "<a href=$1>");
        text = UnsupportedHtmlTags().Replace(text, string.Empty);
        text = System.Net.WebUtility.HtmlDecode(text);
        text = UnescapedAmpersand().Replace(text, "&amp;");

        return text.Trim();
    }
    
    public static string ClampPangoMarkup(string pangoMarkup, int maxLines, int maxVisibleChars, out bool wasTruncated)
    {
        wasTruncated = false;

        if (string.IsNullOrEmpty(pangoMarkup))
            return string.Empty;

        var openTags = new Stack<string>();
        var result = new System.Text.StringBuilder(Math.Min(pangoMarkup.Length, maxVisibleChars + 64));
        var visibleChars = 0;
        var lineCount = 1;

        var lastWordBoundary = -1;
        var openTagsAtWordBoundary = Array.Empty<string>();

        for (var i = 0; i < pangoMarkup.Length; i++)
        {
            var c = pangoMarkup[i];

            // 1. Copy XML/Pango tags intact without counting them as visible characters:
            if (c == '<')
            {
                var tagEnd = pangoMarkup.IndexOf('>', i);
                if (tagEnd == -1)
                    break;

                var tag = pangoMarkup[i..(tagEnd + 1)];
                result.Append(tag);

                if (tag.StartsWith("</", StringComparison.Ordinal))
                {
                    if (openTags.Count > 0)
                        openTags.Pop();
                }
                else if (!tag.EndsWith("/>", StringComparison.Ordinal))
                {
                    var nameEnd = tag.IndexOfAny([' ', '>']);
                    var tagName = nameEnd > 1 ? tag[1..nameEnd] : string.Empty;

                    if (!string.IsNullOrEmpty(tagName))
                        openTags.Push(tagName);
                }

                i = tagEnd;
                continue;
            }

            // 2. Copy XML entities (&amp;, &quot;, etc.) intact as 1 visible character:
            if (c == '&')
            {
                var semiIndex = pangoMarkup.IndexOf(';', i);
                if (semiIndex != -1 && semiIndex - i <= 10)
                {
                    result.Append(pangoMarkup[i..(semiIndex + 1)]);
                    visibleChars++;
                    i = semiIndex;
                    continue;
                }
            }

            // 3. Enforce max line count:
            if (c == '\n')
            {
                lineCount++;
                if (lineCount > maxLines)
                {
                    wasTruncated = true;
                    break;
                }
            }

            // 4. Enforce max visible character count (rewind to last word boundary):
            if (visibleChars >= maxVisibleChars)
            {
                wasTruncated = true;

                if (lastWordBoundary > 0)
                {
                    result.Length = lastWordBoundary;
                    openTags = new Stack<string>(openTagsAtWordBoundary.Reverse());
                }

                break;
            }

            if (char.IsWhiteSpace(c))
            {
                lastWordBoundary = result.Length;
                openTagsAtWordBoundary = openTags.ToArray();
            }

            result.Append(c);
            visibleChars++;
        }

        if (!wasTruncated)
            return pangoMarkup;

        // 5. Trim trailing whitespace, close any open tags, and append ellipsis:
        while (result.Length > 0 && char.IsWhiteSpace(result[^1]))
            result.Length--;

        while (openTags.Count > 0)
            result.Append($"</{openTags.Pop()}>");

        result.Append("...");
        return result.ToString();
    }
    
    // Pre-compiled GeneratedRegex patterns:
    [GeneratedRegex(@"<img\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex HtmlRemoveImgTags();
    [GeneratedRegex(@"<video\b[^>]*>.*?</video>", RegexOptions.Singleline | RegexOptions.IgnoreCase)] private static partial Regex HtmlRemoveVideoTags();
    [GeneratedRegex("</video>", RegexOptions.IgnoreCase)] private static partial Regex HtmlRemoveClosureVideoTags();
    [GeneratedRegex(@"<source\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex HtmlRemoveSourceTags();
    [GeneratedRegex(@"<hr\s*/?>", RegexOptions.IgnoreCase)] private static partial Regex HtmlRemoveHrTags();
    [GeneratedRegex(@"<\s*br\s*/?>", RegexOptions.IgnoreCase)] private static partial Regex BrToNewLine();
    [GeneratedRegex(@"<\s*/p\s*>\s*<\s*p[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex ParagraphBreakToNewLine();
    [GeneratedRegex(@"<\s*/?p[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex RemainingParagraphTags();
    [GeneratedRegex(@"<\s*li[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex ListItemToBullet();
    [GeneratedRegex(@"<\s*/?(li|ul|ol)[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex ListContainersAndClosures(); 
    [GeneratedRegex(@"<\s*(/?)\s*strong\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex StrongToBold();
    [GeneratedRegex(@"<\s*(/?)\s*em\b[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex EmToItalic();
    [GeneratedRegex(@"<(?!/?(b|i|u|a)\b)[^>]+>", RegexOptions.IgnoreCase)] private static partial Regex UnsupportedHtmlTags();
    [GeneratedRegex(@"&(?!amp;|lt;|gt;|quot;|apos;)")] private static partial Regex UnescapedAmpersand();
    [GeneratedRegex(@"<a\b[^>]*?\bhref\s*=\s*([""'][^""']*[""'])[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex CleanAnchorTags();
    [GeneratedRegex(@"<[^>]+>")] public static partial Regex AllTags();
}