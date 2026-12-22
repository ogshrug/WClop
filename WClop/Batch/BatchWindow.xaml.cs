using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using WClop.Core.Batch;
using WClop.Core.DropZone;
using WClop.Core.Logging;
using WClop.Core.Optimisation;
using MessageBox = System.Windows.MessageBox;

namespace WClop.Batch
{
    /// <summary>
    /// Many files at once (project.md §18.4): pick a preset, start, watch per-file progress, stop, or restore
    /// everything from the batch backup. Opened by dropping a folder or lots of files, or from the tray.
    /// </summary>
    public partial class BatchWindow : Window
    {
        private readonly FileOptimisationService _service;
        private readonly List<string> _dropped;
        private readonly DispatcherTimer _refresh;
        private IReadOnlyList<BatchItem> _items = [];
        private BatchJob? _job;
        private bool _running;
        private bool _collecting;

        internal BatchWindow(FileOptimisationService service, IReadOnlyList<string> dropped, DropPreset preset, bool keepOriginals)
        {
            _service = service;
            _dropped = [.. dropped];
            InitializeComponent();

            PresetBox.ItemsSource = DropPresets.All;
            PresetBox.SelectedItem = preset;
            KeepOriginalsBox.IsChecked = keepOriginals;
            // UI updates are coalesced: rows update themselves, the totals every quarter second.
            _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => UpdateTotals(), Dispatcher);

            Loaded += async (_, _) => await CollectAsync();
            Closing += (_, e) =>
            {
                if (_running && MessageBox.Show(this, "Stop the batch? Files already done stay optimised.", "WClop",
                        MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }

                _job?.Stop();
                _refresh.Stop();
            };
        }

        private async Task CollectAsync()
        {
            _collecting = true;
            StartButton.IsEnabled = SubfoldersBox.IsEnabled = false;
            Heading.Text = "Collecting files…";
            EmptyHint.Visibility = Visibility.Collapsed;
            var subfolders = SubfoldersBox.IsChecked == true;
            var dropped = _dropped.ToList();
            _items = await Task.Run(() => BatchJob.Collect(dropped, subfolders));
            Files.ItemsSource = _items;
            _collecting = false;
            SetControls(running: false);
            UpdateTotals();
        }

        private async void Subfolders_Click(object sender, RoutedEventArgs e)
        {
            if (!_running && _job is null)
                await CollectAsync();
        }

        private async void Start_Click(object sender, RoutedEventArgs e)
        {
            var options = new BatchOptions
            {
                Preset = (DropPreset?)PresetBox.SelectedItem ?? DropPresets.All[0],
                KeepOriginals = KeepOriginalsBox.IsChecked == true,
            };

            var backedUp = false;
            _job = new BatchJob(_service, _items);
            _running = true;
            SetControls(running: true);
            _refresh.Start();
            try
            {
                Footer.Text = "Backing up originals…";
                await _job.BackUpAsync(done => Dispatcher.BeginInvoke(() => Overall.Value = (double)done / _items.Count));
                backedUp = true;
                Footer.Text = "Optimising…";
                Overall.Value = 0;
                await _job.RunAsync(options);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Error("Batch: couldn't back up the originals", ex);
                MessageBox.Show(this, $"The originals couldn't be backed up, so nothing was changed.\n\n{ex.Message}", "WClop",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                _running = false;
                _refresh.Stop();
                if (backedUp)
                {
                    Overall.Value = _job.IsStopped ? Overall.Value : 1;
                    Footer.Text = (_job.IsStopped ? "Stopped. " : "Finished. ") + "Originals are kept in the batch backup until you delete it.";
                }
                else
                {
                    // Nothing was changed: leave the batch ready to start again.
                    _job = null;
                    Overall.Value = 0;
                    Footer.Text = "Not started: the originals couldn't be backed up.";
                }

                UpdateTotals();
                SetControls(running: false);
            }
        }

        private void Stop_Click(object sender, RoutedEventArgs e)
        {
            _job?.Stop();
            StopButton.IsEnabled = false;
            Footer.Text = "Stopping after the files in progress…";
        }

        private async void Restore_Click(object sender, RoutedEventArgs e)
        {
            if (_job is null || MessageBox.Show(this,
                    "Put every original back from the batch backup? Optimised files and copies from this batch are replaced or removed.",
                    "WClop", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            RestoreButton.IsEnabled = false;
            var restored = await _job.RestoreAllAsync();
            Footer.Text = $"Restored {restored} of {_items.Count} originals.";
            UpdateTotals();
        }

        /// <summary>Files can be added until the batch starts; after one has finished, a drop begins the next.</summary>
        private void Window_DragOver(object sender, System.Windows.DragEventArgs e)
        {
            e.Effects = !_running && !_collecting && e.Data.GetDataPresent(System.Windows.DataFormats.FileDrop)
                ? System.Windows.DragDropEffects.Copy
                : System.Windows.DragDropEffects.None;
            e.Handled = true;
        }

        private async void Window_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (_running || _collecting || e.Data.GetData(System.Windows.DataFormats.FileDrop) is not string[] { Length: > 0 } paths)
                return;
            e.Handled = true;
            if (_job is not null)
                Reset();
            _dropped.AddRange(paths);
            await CollectAsync();
        }

        private void New_Click(object sender, RoutedEventArgs e)
        {
            Reset();
            SetControls(running: false);
            UpdateTotals();
        }

        /// <summary>Forgets the finished batch (its backups stay on disk).</summary>
        private void Reset()
        {
            _job = null;
            _dropped.Clear();
            _items = [];
            Files.ItemsSource = _items;
            Footer.Text = "";
            Overall.Value = 0;
        }

        private void Files_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if ((e.OriginalSource as FrameworkElement)?.DataContext is not BatchItem item || !File.Exists(item.CurrentPath))
                return;
            try
            {
                Process.Start(new ProcessStartInfo(item.CurrentPath) { UseShellExecute = true })?.Dispose();
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                Log.Warn($"Batch: couldn't open {item.RelativePath}: {ex.Message}");
            }
        }

        private void Backups_Click(object sender, RoutedEventArgs e)
        {
            if (_job is not null && Directory.Exists(_job.BackupFolder))
                Process.Start(new ProcessStartInfo(_job.BackupFolder) { UseShellExecute = true });
        }

        private void SetControls(bool running)
        {
            PresetBox.IsEnabled = KeepOriginalsBox.IsEnabled = SubfoldersBox.IsEnabled = !running && _job is null;
            StartButton.IsEnabled = !running && _job is null && _items.Count > 0;
            StopButton.IsEnabled = running;
            RestoreButton.IsEnabled = !running && _job is not null;
            BackupsButton.IsEnabled = _job is not null;
            NewButton.Visibility = !running && _job is not null ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateTotals()
        {
            var total = _items.Sum(i => i.OldSize);
            var finished = _items.Count(i => i.State is not (BatchItemState.Waiting or BatchItemState.Working));
            var done = _items.Where(i => i.State == BatchItemState.Done).ToList();
            var saved = done.Sum(i => i.Saved);
            var failed = _items.Count(i => i.State == BatchItemState.Failed);

            Heading.Text = _items.Count == 0
                ? _dropped.Count == 0 ? "New batch" : "No images, videos, PDFs or audio found"
                : $"{_items.Count} {(_items.Count == 1 ? "file" : "files")} · {OptimisationJob.FormatBytes(total)}";
            EmptyHint.Visibility = _items.Count == 0 && !_collecting ? Visibility.Visible : Visibility.Collapsed;
            Summary.Text = _items.Count == 0
                ? "Drop files or folders on this window to add them."
                : _job is null
                ? "Pick a compression preset and press Start. Every original is backed up first."
                : $"{finished} of {_items.Count} finished · {done.Count} optimised" + (failed > 0 ? $" · {failed} failed" : "") +
                  $" · saved {OptimisationJob.FormatBytes(saved)}" +
                  (total > 0 ? $" ({(double)saved / total:P0})" : "");

            if (_running && _job is not null && Footer.Text == "Optimising…")
            {
                var progress = _items.Sum(i => i.State == BatchItemState.Working ? i.Progress : i.State == BatchItemState.Waiting ? 0 : 1);
                Overall.Value = _items.Count == 0 ? 0 : progress / _items.Count;
            }
        }
    }
}
