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

        private enum LibraryTab { Movies, WebSeries }

        private LibraryTab libraryTab;
        private FlowLayoutPanel libraryTabs;
        private Button moviesTab, seriesTab;

        private void BuildLibraryTabs()
        {
            libraryTabs = Row();
            libraryTabs.AccessibleName = "Library categories";
            moviesTab = Action("Movies", 104, (sender, args) => SelectLibraryTab(LibraryTab.Movies));
            seriesTab = Action("Web Series", 128, (sender, args) => SelectLibraryTab(LibraryTab.WebSeries));
            libraryTabs.Controls.AddRange(new Control[] { moviesTab, seriesTab });
            library.Controls.Add(libraryTabs, 0, 1);
        }

        private void SelectLibraryTab(LibraryTab selection)
        {
            if (section != 0 || libraryTab == selection) return;
            libraryTab = selection;
            selectedGenre = null;
            spotlightSelection = null;
            page = 0;
            RefreshLibraryTabs();
            RenderGrid();
        }

        private void RefreshLibraryTabs()
        {
            bool inLibrary = section == 0;
            bool moviesSelected = libraryTab == LibraryTab.Movies;
            libraryTabs.Visible = inLibrary;
            library.RowStyles[1].Height = inLibrary ? (float)(43 * spotlightScale) : 0;
            genreBar.Visible = !inLibrary || moviesSelected;
            library.RowStyles[2].Height = !inLibrary || moviesSelected ? (float)(43 * spotlightScale) : 0;
            StyleLibraryTab(moviesTab, moviesSelected);
            StyleLibraryTab(seriesTab, !moviesSelected);
        }

        private static void StyleLibraryTab(Button tab, bool selected)
        {
            tab.BackColor = selected ? Accent : Hover;
            tab.ForeColor = selected ? Color.FromArgb(11, 39, 42) : Ink;
            tab.FlatAppearance.MouseOverBackColor = selected ? Color.FromArgb(163, 249, 236) : Color.FromArgb(52, 76, 91);
            tab.AccessibleDescription = selected ? "Selected library category" : "Switch library category";
        }

        private string EmptyLibraryMessage(string query)
        {
            if (scanning) return "Scanning folders…";
            if (section == 1) return query.Length > 0 ? "No recent videos match your search." : "Videos you play will appear here.";
            if (libraryTab == LibraryTab.WebSeries)
                return query.Length > 0 ? "No series or episodes match your search." : "No web series found. Add a folder with named episodes.";
            if (query.Length > 0 || selectedGenre != null) return "No movies match your filters.";
            return "No movies found. Add a folder with movies to get started.";
        }

        private string LibraryItemCount(int count)
        {
            string label = section == 1 ? (count == 1 ? "video" : "videos") :
                libraryTab == LibraryTab.WebSeries ? "series" :
                (count == 1 ? "movie" : "movies");
            return String.Format("{0} {1}", count, label);
        }


        private VideoSeries SeriesFor(string path)
        {
            VideoSeries series;
            return path != null && seriesByPath.TryGetValue(path, out series) ? series : null;
        }

        private VideoSeries LibrarySeriesFor(string path)
        {
            return section == 0 && libraryTab == LibraryTab.WebSeries ? SeriesFor(path) : null;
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

                if (!seen.Add(series.Representative)) continue;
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
