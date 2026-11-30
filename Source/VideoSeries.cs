using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace FrameDeck
{
    internal sealed class SeriesEpisode
    {
        public string Path { get; set; }
        public int Season { get; set; }
        public int Number { get; set; }
        public string Title { get; set; }
        public string Code { get { return String.Format(CultureInfo.InvariantCulture, "S{0:00}E{1:00}", Season, Number); } }
    }

    internal sealed class VideoSeries
    {
        private const RegexOptions PatternOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        private static readonly Regex SeasonFolder = new Regex(@"\A(?:season[\s._-]*|s)(\d{1,2})\z", PatternOptions);
        private static readonly Regex EpisodePattern = new Regex(
            @"(?<![\p{L}\p{N}])(?:s(?<season>\d{1,2})[ ._-]*e|(?<season>\d{1,2})x|(?:episode|ep|e)[ ._-]*)(?<episode>\d{1,3})(?!\d)", PatternOptions);
        private static readonly Regex NumberedEpisode = new Regex(@"\A(?<episode>\d{1,3})(?=$|[ ._-])", PatternOptions);
        private static readonly Regex TitledNumber = new Regex(@"(?<title>.+?)[ ._-]+(?<episode>\d{1,3})(?=$|[ ._-])", PatternOptions);

        public string Title { get; private set; }
        public string Directory { get; private set; }
        public SeriesEpisode[] Episodes { get; private set; }
        public string Representative { get { return Episodes[0].Path; } }

        private sealed class Candidate
        {
            public string Title;
            public string Directory;
            public SeriesEpisode Episode;
            public bool Explicit;
        }

        internal static Dictionary<string, VideoSeries> Index(IEnumerable<string> paths)
        {
            var index = new Dictionary<string, VideoSeries>(StringComparer.OrdinalIgnoreCase);
            var candidates = paths.Select(Parse).Where(candidate => candidate != null);
            foreach (var group in candidates.GroupBy(candidate => candidate.Directory + "\0" + TitleKey(candidate.Title),
                StringComparer.OrdinalIgnoreCase))
            {
                var episodes = group.Select(candidate => candidate.Episode).OrderBy(episode => episode.Season)
                    .ThenBy(episode => episode.Number).ThenBy(episode => episode.Path, StringComparer.CurrentCultureIgnoreCase).ToArray();
                if (!group.Any(candidate => candidate.Explicit) && episodes.Select(episode => episode.Code).Distinct().Count() < 2)
                    continue;

                var first = group.First();
                var series = new VideoSeries { Title = first.Title, Directory = first.Directory, Episodes = episodes };
                foreach (var episode in episodes) index[episode.Path] = series;
            }
            return index;
        }

        private static Candidate Parse(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            string directory = Path.GetDirectoryName(path);
            if (String.IsNullOrEmpty(directory)) return null;
            string folder = Path.GetFileName(directory);
            Match seasonFolder = SeasonFolder.Match(folder);
            if (seasonFolder.Success) directory = Path.GetDirectoryName(directory) ?? directory;
            string folderTitle = Clean(Path.GetFileName(directory));
            int season = seasonFolder.Success ? Number(seasonFolder.Groups[1]) : 1;

            Match match = EpisodePattern.Match(name);
            string title = match.Success ? Clean(name.Substring(0, match.Index)) : "";
            bool explicitEpisode = match.Success;
            if (!explicitEpisode)
            {
                match = NumberedEpisode.Match(name);
                if (!match.Success)
                {
                    match = TitledNumber.Match(name);
                    if (!match.Success || TitleKey(Clean(match.Groups["title"].Value)) != TitleKey(folderTitle)) return null;
                }

                if (String.IsNullOrEmpty(folderTitle) || new[] { "videos", "movies", "downloads", "tv", "shows" }
                    .Contains(folderTitle, StringComparer.OrdinalIgnoreCase)) return null;
            }
            if (match.Groups["season"].Success) season = Number(match.Groups["season"]);
            int episode = Number(match.Groups["episode"]);
            if (episode < 1) return null;
            if (String.IsNullOrEmpty(title)) title = folderTitle;
            if (String.IsNullOrEmpty(title)) return null;
            // A proper series folder keeps alternate filename styles and separate seasons together.
            if (TitleKey(title) == TitleKey(folderTitle) || TitleKey(folderTitle) == TitleKey(title) + YearSuffix(folderTitle))
                title = folderTitle;

            string remainder = name.Substring(match.Index + match.Length);
            string episodeTitle = Clean(remainder);
            if (String.IsNullOrEmpty(episodeTitle) || episodeTitle.Equals(Clean(name), StringComparison.OrdinalIgnoreCase))
                episodeTitle = "Episode " + episode.ToString(CultureInfo.CurrentCulture);
            return new Candidate {
                Title = title, Directory = directory, Explicit = explicitEpisode || seasonFolder.Success,
                Episode = new SeriesEpisode { Path = path, Season = season, Number = episode, Title = episodeTitle }
            };
        }

        private static string YearSuffix(string title)
        {
            Match match = Regex.Match(title, @"\b(?:19|20)\d{2}\)?\z");
            return match.Success ? match.Value.TrimEnd(')') : "";
        }

        private static int Number(Group group)
        {
            int number;
            return Int32.TryParse(group.Value, NumberStyles.None, CultureInfo.InvariantCulture, out number) ? number : 0;
        }

        private static string TitleKey(string text)
        {
            return new string(text.Where(Char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        }

        private static string Clean(string text)
        {
            if (String.IsNullOrEmpty(text)) return "";
            string name = Regex.Split(text.Trim(' ', '.', '-', '_', '[', ']'),
                @"(?:\A|[ ._-])(?:2160p|1080[pi]|720p|480p|4k|web[- .]?(?:dl|rip)|blu[- .]?ray|b[dr]rip|remux|hdtv|x26[45]|hevc)(?=\z|[ ._()-])",
                PatternOptions)[0];
            return Regex.Replace(name, @"[.\s_]+", " ").Trim(' ', '-', '[', ']');
        }
    }
}
