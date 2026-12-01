using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace FrameDeck
{
    internal sealed partial class DeckWindow
    {
        private TableLayoutPanel playbackStage, playbackHeader, episodePane;
        private ListBox episodeList;
        private PlayerButton episodePlaylistButton;
        private Button playListedEpisode;
        private VideoSeries playlistSeries;
        private bool episodePlaylistOpen = true;

        private void BuildEpisodePlaylist()
        {
            episodePane = new TableLayoutPanel {
                Dock = DockStyle.Fill, Margin = new Padding(8, 0, 0, 0), Padding = new Padding(10, 6, 10, 8),
                BackColor = Sidebar, ColumnCount = 1, RowCount = 3
            };
            episodePane.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            episodePane.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            episodePane.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            var label = Caption("Episode playlist", strong, Ink);
            label.Dock = DockStyle.Fill;
            label.Margin = Padding.Empty;
            episodeList = new ListBox {
                Dock = DockStyle.Fill, Margin = Padding.Empty, BackColor = Tile, ForeColor = Ink, Font = regular,
                BorderStyle = BorderStyle.None, IntegralHeight = false, HorizontalScrollbar = true,
                FormattingEnabled = true, AccessibleName = "Episode playlist"
            };
            episodeList.Format += (sender, args) => {
                var episode = (SeriesEpisode)args.ListItem;
                string text = episode.Title == "Episode " + episode.Number ? episode.Code : episode.Code + "  " + episode.Title;
                args.Value = SameEpisode(episode.Path, activeFile) ? "▶  " + text : text;
            };
            playListedEpisode = Action("Play selected", 124, (sender, args) => PlayPlaylistSelection());
            playListedEpisode.Margin = new Padding(0, 5, 0, 0);
            episodeList.SelectedIndexChanged += (sender, args) => playListedEpisode.Enabled = episodeList.SelectedIndex >= 0;
            episodeList.MouseDoubleClick += (sender, args) => {
                if (episodeList.IndexFromPoint(args.Location) >= 0) PlayPlaylistSelection();
            };
            episodeList.KeyDown += (sender, args) => {
                if (args.KeyCode != Keys.Enter) return;
                args.SuppressKeyPress = true;
                PlayPlaylistSelection();
            };
            episodePane.Controls.Add(label, 0, 0);
            episodePane.Controls.Add(episodeList, 0, 1);
            episodePane.Controls.Add(playListedEpisode, 0, 2);
            playbackStage.Controls.Add(episodePane, 1, 0);
        }

        private static bool SameEpisode(string left, string right)
        {
            return StringComparer.OrdinalIgnoreCase.Equals(left, right);
        }

        private void ToggleEpisodePlaylist()
        {
            episodePlaylistOpen = !episodePlaylistOpen;
            ApplyEpisodePlaylistLayout();
        }

        private void ApplyEpisodePlaylistLayout()
        {
            bool available = section == 2 && playlistSeries != null && !miniPlayer && !fullScreen && !cleanView;
            bool show = available && episodePlaylistOpen;
            episodePlaylistButton.Visible = available;
            playbackHeader.ColumnStyles[2].Width = available ? (float)(47 * GetDeviceScale()) : 0;
            episodePane.Visible = show;
            playbackStage.ColumnStyles[1].Width = show ? (float)(250 * GetDeviceScale()) : 0;
            SetPlayerGlyph(episodePlaylistButton, PlayerGlyph.Episodes, show ? "Hide episode playlist" : "Show episode playlist");
        }

        private void UpdateEpisodePlaylist()
        {
            var series = SeriesFor(activeFile);
            if (series != null && !ReferenceEquals(series, playlistSeries)) episodePlaylistOpen = true;
            playlistSeries = series;
            ApplyEpisodePlaylistLayout();
            episodeList.BeginUpdate();
            try
            {
                episodeList.Items.Clear();
                if (series != null)
                {
                    episodeList.Items.AddRange(series.Episodes);
                    episodeList.SelectedIndex = Array.FindIndex(series.Episodes, item => SameEpisode(item.Path, activeFile));
                    if (episodeList.SelectedIndex >= 0)
                        episodeList.TopIndex = Math.Max(0, episodeList.SelectedIndex - 2);
                }
                playListedEpisode.Enabled = episodeList.SelectedIndex >= 0;
            }
            finally { episodeList.EndUpdate(); }
        }

        private void PlayPlaylistSelection()
        {
            var episode = episodeList.SelectedItem as SeriesEpisode;
            if (episode != null && (!attemptedPlayback || !SameEpisode(episode.Path, activeFile))) Play(episode.Path, true);
        }

        private bool TryPlayNextEpisode()
        {
            if (playlistSeries == null) return false;
            int index = Array.FindIndex(playlistSeries.Episodes, item => SameEpisode(item.Path, activeFile));
            if (index < 0) return false;
            var finished = playlistSeries.Episodes[index];
            var next = playlistSeries.Episodes.Skip(index + 1).FirstOrDefault(item =>
                (item.Season != finished.Season || item.Number != finished.Number) && File.Exists(item.Path));
            if (next == null) return false;

            CancelQueuedSeek();
            DetachRendererInput();
            engine.Stop();
            attemptedPlayback = false;
            OpenPlayback(next.Path, false, false);
            return true;
        }
    }
}
