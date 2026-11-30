using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FrameDeck
{
    internal sealed partial class DeckWindow
    {
        private Dictionary<string, VideoSeries> seriesByPath = new Dictionary<string, VideoSeries>(StringComparer.OrdinalIgnoreCase);

        private VideoSeries SeriesFor(string path)
        {
            VideoSeries series;
            return path != null && seriesByPath.TryGetValue(path, out series) ? series : null;
        }

        private VideoSeries LibrarySeriesFor(string path)
        {
            return section == 0 ? SeriesFor(path) : null;
        }

        private IEnumerable<string> FilterLibraryItems(string query)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in VideosForSection())
            {
                VideoSeries series = LibrarySeriesFor(path);
                if (series == null)
                {
                    if (MatchesGenre(path) && (SearchContains(MovieName.FromPath(path).Label, query) ||
                        SearchContains(DisplayName(path), query))) yield return path;
                    continue;
                }

                if (!seen.Add(series.Representative) ||
                    (selectedGenre != null && !series.Episodes.Any(episode => MatchesGenre(episode.Path)))) continue;
                if (SearchContains(series.Title, query) || series.Episodes.Any(episode => SearchContains(episode.Code, query) ||
                    SearchContains(episode.Title, query) || SearchContains(DisplayName(episode.Path), query)))
                    yield return series.Representative;
            }
        }

        private static bool SearchContains(string value, string query)
        {
            return value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private void SelectLibraryCard(ArtworkTarget target)
        {
            SelectSpotlight(target);
            if (target.Series != null) OpenSeries(target.Series, target.Picture.CopyPicture());
        }

        private void PlaySpotlight()
        {
            if (featured == null) ChooseVideo();
            else if (featuredTarget != null && featuredTarget.Series != null) ShowMovieDetails(featuredTarget);
            else Play(featured, true);
        }

        private static string EpisodeCount(VideoSeries series)
        {
            return series.Episodes.Length + (series.Episodes.Length == 1 ? " episode" : " episodes");
        }

        private SeriesEpisode RecentEpisode(VideoSeries series)
        {
            return state.Recent.Where(state.Positions.ContainsKey)
                .Select(path => series.Episodes.FirstOrDefault(episode => StringComparer.OrdinalIgnoreCase.Equals(episode.Path, path)))
                .FirstOrDefault(episode => episode != null);
        }

        private void OpenSeries(VideoSeries series, Bitmap image)
        {
            using (var dialog = NewArtworkDialog(series.Title, 725, 460))
            {
                var artwork = new Artwork(0, false) { Dock = DockStyle.Left, Width = 173, Margin = Padding.Empty };
                artwork.SetPicture(image, true);
                var content = new TableLayoutPanel {
                    Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(16, 0, 0, 0)
                };
                content.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
                content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                content.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
                var title = Caption(series.Title, heading, Ink);
                title.Dock = DockStyle.Fill;
                tips.SetToolTip(title, series.Title);
                var episodes = new ListView {
                    Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false,
                    HideSelection = false, BackColor = Tile, ForeColor = Ink, Font = regular, AccessibleName = "Episodes"
                };
                episodes.Columns.Add("Episode", 106);
                episodes.Columns.Add("Title", 240);
                episodes.Columns.Add("Progress", 112);
                episodes.Resize += (sender, args) => episodes.Columns[1].Width = Math.Max(100, episodes.ClientSize.Width - 240);
                SeriesEpisode recent = RecentEpisode(series);
                ListViewItem initial = null;
                foreach (var season in series.Episodes.GroupBy(episode => episode.Season))
                {
                    var group = new ListViewGroup(season.Key == 0 ? "Specials" : "Season " + season.Key);
                    episodes.Groups.Add(group);
                    foreach (var episode in season)
                    {
                        long position;
                        string progress = state.Positions.TryGetValue(episode.Path, out position) ? FormatTime(position) : "";
                        var item = new ListViewItem(new[] { episode.Code, episode.Title, progress }, group) { Tag = episode };
                        episodes.Items.Add(item);
                        if (initial == null || episode == recent) initial = item;
                    }
                }

                SeriesEpisode selection = null;
                var actions = Row();
                var play = Action("Play episode", 140, (sender, args) => {
                    if (episodes.SelectedItems.Count == 0) return;
                    selection = (SeriesEpisode)episodes.SelectedItems[0].Tag;
                    dialog.DialogResult = DialogResult.OK;
                }, true);
                episodes.SelectedIndexChanged += (sender, args) => {
                    play.Enabled = episodes.SelectedItems.Count != 0;
                    play.Text = play.Enabled && state.Positions.ContainsKey(((SeriesEpisode)episodes.SelectedItems[0].Tag).Path)
                        ? "Resume episode" : "Play episode";
                };
                episodes.ItemActivate += (sender, args) => play.PerformClick();
                actions.Controls.Add(play);
                var close = Action("Close", 85, (sender, args) => dialog.DialogResult = DialogResult.Cancel);
                actions.Controls.Add(close);
                content.Controls.Add(title, 0, 0);
                content.Controls.Add(episodes, 0, 1);
                content.Controls.Add(actions, 0, 2);
                dialog.Controls.Add(content);
                dialog.Controls.Add(artwork);
                dialog.CancelButton = close;
                dialog.Shown += (sender, args) => {
                    if (initial != null) { initial.Selected = true; initial.Focused = true; initial.EnsureVisible(); }
                    episodes.Focus();
                };
                if (dialog.ShowDialog(this) == DialogResult.OK && selection != null) Play(selection.Path, true);
            }
        }
    }
}
