using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Shapes;
using Microsoft.Win32;

namespace FileCopier
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private CancellationTokenSource _cancellationTokenSource;
        private DateTime _startTime;
        private long _totalBytesCopied;
        private long _totalFileSize;

        public MainWindow()
        {
            InitializeComponent();
        }

        // Вибір вихідного файлу
        private async void Source_Button_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Виберіть файл для копіювання",
                Filter = "Всі файли (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                fromTextBox.Text = dialog.FileName;

                // Отримуємо розмір файлу
                var fileInfo = new FileInfo(dialog.FileName);
                _totalFileSize = fileInfo.Length;

                txtStatus.Text = $"✅ Вибрано файл: {Path.GetFileName(dialog.FileName)} ({FormatFileSize(_totalFileSize)})";
                await AddToLogAsync($"Вибрано файл: {dialog.FileName}");
            }
        }

        // Вибір папки призначення
        private void Dest_Button_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                dialog.Description = "Виберіть папку для збереження";

                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    toTextBox.Text = dialog.SelectedPath;
                    txtStatus.Text = $"📁 Вибрано папку: {dialog.SelectedPath}";
                }
            }
        }

        private async void Copy_Button_Click(object sender, RoutedEventArgs e)
        {
            if (!ValidateInputs())
                return;

            btnCopy.IsEnabled = false;
            btnCancel.IsEnabled = true;
            progressBar.Value = 0;
            txtStatus.Text = "Копіювання запущено...";
            txtProgressInfo.Text = "Початок копіювання...";

            _cancellationTokenSource = new CancellationTokenSource();
            _totalBytesCopied = 0;
            _startTime = DateTime.Now;

            try
            {
                string sourcePath = fromTextBox.Text;
                string destPath = GetDestinationPath();

                await AddToLogAsync($"Початок копіювання: {Path.GetFileName(sourcePath)}");

                await CopyFileAsync(sourcePath, destPath, _cancellationTokenSource.Token);

                txtStatus.Text = $"Копіювання завершено!";
                txtProgressInfo.Text = $"Файл збережено: {destPath}";
                await AddToLogAsync($"Копіювання завершено: {destPath}");

                MessageBox.Show($"Файл успішно скопійовано\n{destPath}", "Успіх",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (OperationCanceledException)
            {
                txtStatus.Text = "Копіювання скасовано";
                txtProgressInfo.Text = "Операцію скасовано";
                await AddToLogAsync("Копіювання скасовано");

                string destPath = GetDestinationPath();
                if (File.Exists(destPath))
                {
                    try { File.Delete(destPath); } catch { }
                }
            }
            catch (Exception ex)
            {
                txtStatus.Text = $"Помилка: {ex.Message}";
                txtProgressInfo.Text = "Помилка копіювання";
                await AddToLogAsync($"ПОМИЛКА: {ex.Message}");
                MessageBox.Show($"Помилка при копіюванні:\n{ex.Message}", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                btnCopy.IsEnabled = true;
                btnCancel.IsEnabled = false;
                _cancellationTokenSource?.Dispose();
                _cancellationTokenSource = null;
            }
        }

        private void Cancel_Button_Click(object sender, RoutedEventArgs e)
        {
            _cancellationTokenSource?.Cancel();
            txtStatus.Text = "Скасування...";
            btnCancel.IsEnabled = false;
        }

        private bool ValidateInputs()
        {
            if (string.IsNullOrWhiteSpace(fromTextBox.Text))
            {
                MessageBox.Show("Виберіть файл для копіювання!", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!File.Exists(fromTextBox.Text))
            {
                MessageBox.Show("Файл не існує!", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            if (string.IsNullOrWhiteSpace(toTextBox.Text))
            {
                MessageBox.Show("Виберіть папку призначення!", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (!Directory.Exists(toTextBox.Text))
            {
                MessageBox.Show("Папка призначення не існує!", "Помилка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return false;
            }

            return true;
        }

        private string GetDestinationPath()
        {
            string fileName = string.IsNullOrWhiteSpace(fileNameTextBox.Text)
                ? Path.GetFileName(fromTextBox.Text)
                : fileNameTextBox.Text;

            // Додаємо розширення, якщо потрібно
            if (!Path.HasExtension(fileName) && Path.HasExtension(fromTextBox.Text))
            {
                fileName += Path.GetExtension(fromTextBox.Text);
            }

            return Path.Combine(toTextBox.Text, fileName);
        }

        private async Task CopyFileAsync(string sourcePath, string destPath, CancellationToken cancellationToken)
        {
            const int bufferSize = 81920; 

            using (var sourceStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize, true))
            using (var destStream = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize, true))
            {
                long totalBytes = sourceStream.Length;
                byte[] buffer = new byte[bufferSize];
                int bytesRead;

                while ((bytesRead = await sourceStream.ReadAsync(buffer, 0, buffer.Length, cancellationToken)) > 0)
                {
                    await destStream.WriteAsync(buffer, 0, bytesRead, cancellationToken);

                    _totalBytesCopied += bytesRead;
                    int progress = (int)((_totalBytesCopied * 100) / totalBytes);

                    await Dispatcher.InvokeAsync(() =>
                    {
                        progressBar.Value = progress;

                        var elapsed = DateTime.Now - _startTime;
                        string speed = "";
                        if (elapsed.TotalSeconds > 0)
                        {
                            double speedMBps = (_totalBytesCopied / 1024.0 / 1024.0) / elapsed.TotalSeconds;
                            speed = $" | Швидкість: {speedMBps:F1} MB/s";
                        }

                        txtProgressInfo.Text = $"Копіюється: {FormatFileSize(_totalBytesCopied)} / {FormatFileSize(totalBytes)}{speed}";
                    });

                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
        }

        private async Task AddToLogAsync(string message)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                processesList.Items.Insert(0, $"[{DateTime.Now:HH:mm:ss}] {message}");
                if (processesList.Items.Count > 50)
                    processesList.Items.RemoveAt(processesList.Items.Count - 1);
            });
        }


        private string FormatFileSize(long bytes)
        {
            string[] sizes = { "Б", "КБ", "МБ", "ГБ" };
            double len = bytes;
            int order = 0;
            while (len >= 1024 && order < sizes.Length - 1)
            {
                order++;
                len = len / 1024;
            }
            return $"{len:0.##} {sizes[order]}";
        }
    }
}