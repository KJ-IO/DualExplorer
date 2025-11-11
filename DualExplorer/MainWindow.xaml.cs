using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace WpfFileExplorerApp
{
    public class FileItem
    {
        public string FileName { get; set; } = "";
        public ImageSource FileIcon { get; set; }
        public string FullPath { get; set; } = ""; // D&Dと削除処理のためにフルパスも保持
    }

    public partial class MainWindow : Window
    {
        // 設定ファイルから読み込む値
        private string _configLeftPath = "";
        private string _configRightPath = "";
        private List<string> _allowedExtensions = new List<string>();

        // 現在のパス
        private string _currentLeftPath = "";
        private string _currentRightPath = "";

        public MainWindow()
        {
            InitializeComponent();
            LoadSettings();
            InitializeWindow();
        }

        /// <summary>
        /// XML設定ファイルから初期パスと拡張子を読み込む
        /// </summary>
        private void LoadSettings()
        {
            try
            {
                string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Settings.xml");
                if (!File.Exists(settingsPath))
                {
                    MessageBox.Show("Settings.xml が見つかりません。", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                    Application.Current.Shutdown();
                    return;
                }

                XDocument doc = XDocument.Load(settingsPath);
                _configLeftPath = doc.Root?.Element("LeftPath")?.Value ?? @"C:\";
                _configRightPath = doc.Root?.Element("RightPath")?.Value ?? @"C:\";

                _allowedExtensions = doc.Root?.Element("AllowedExtensions")?
                                             .Elements("Extension")
                                             .Select(e => e.Value.ToLower())
                                             .ToList() ?? new List<string>();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"設定ファイルの読み込みに失敗しました: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                Application.Current.Shutdown();
            }
        }

        /// <summary>
        /// ウィンドウとコントロールの初期化
        /// </summary>
        private void InitializeWindow()
        {
            // 要件: 起動時は常に最大化
            // (XAMLの WindowState="Maximized" で対応済みですが、コードでも設定可能)
            // this.WindowState = WindowState.Maximized; 

            // パスの初期化
            _currentLeftPath = _configLeftPath;
            _currentRightPath = _configRightPath;

            // 左側ツリービューの初期化
            InitializeTreeView();

            // 左右ファイルリストの初期化
            LoadFiles(_currentLeftPath, leftListView);
            LoadFiles(_currentRightPath, rightListView);
            leftPathTextBlock.Text = _currentLeftPath;
            rightPathTextBlock.Text = _currentRightPath;
        }

        //==============================================================
        // 左側 TreeView の処理
        //==============================================================

        /// <summary>
        /// TreeViewをドライブ一覧で初期化
        /// </summary>
        private void InitializeTreeView()
        {
            leftTreeView.Items.Clear();
            foreach (var drive in DriveInfo.GetDrives())
            {
                TreeViewItem driveItem = new TreeViewItem
                {
                    Header = drive.Name,
                    Tag = drive.RootDirectory.FullName // Tagにフルパスを格納
                };
                // ダミーアイテムを追加（展開可能(+)アイコンを表示するため）
                driveItem.Items.Add("*");
                leftTreeView.Items.Add(driveItem);
            }
        }

        /// <summary>
        /// TreeViewの項目が展開されたときの処理（遅延読み込み）
        /// </summary>
        private void LeftTreeView_Expanded(object sender, RoutedEventArgs e)
        {
            TreeViewItem item = (TreeViewItem)e.OriginalSource;

            // ダミーアイテム "*" がある場合のみ処理（初回展開時）
            if (item.Items.Count == 1 && item.Items[0] is string)
            {
                item.Items.Clear(); // ダミーアイテム削除

                string path = (string)item.Tag;
                try
                {
                    foreach (string dir in Directory.GetDirectories(path))
                    {
                        DirectoryInfo dirInfo = new DirectoryInfo(dir);
                        TreeViewItem dirItem = new TreeViewItem
                        {
                            Header = dirInfo.Name,
                            Tag = dirInfo.FullName
                        };
                        // アクセス権限などでサブディレクトリが取得できない場合に備える
                        try
                        {
                            if (Directory.GetDirectories(dir).Length > 0 || Directory.GetFiles(dir).Length > 0)
                            {
                                dirItem.Items.Add("*"); // サブディレクトリ/ファイルがあればダミーを追加
                            }
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // アクセスできなくても無視
                        }
                        item.Items.Add(dirItem);
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    // アクセス権限がない場合は展開しない
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"ディレクトリの読み込みエラー: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        /// <summary>
        /// TreeViewで選択項目が変更されたときの処理
        /// </summary>
        private void LeftTreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (e.NewValue is TreeViewItem selectedItem)
            {
                string path = (string)selectedItem.Tag;
                _currentLeftPath = path;
                LoadFiles(_currentLeftPath, leftListView);
                leftPathTextBlock.Text = _currentLeftPath;
            }
        }

        //==============================================================
        // 左右 ListView の共通処理
        //==============================================================

        /// <summary>
        /// 指定パスのファイルをListViewに読み込む（拡張子フィルタ適用）
        /// </summary>
        private void LoadFiles(string path, ListView listView)
        {
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                listView.Items.Clear();
                return;
            }

            try
            {
                listView.Items.Clear();
                var files = Directory.GetFiles(path)
                                     .Where(f => _allowedExtensions.Contains(Path.GetExtension(f).ToLower()))
                                     .Select(f => Path.GetFileName(f)); // ファイル名のみ表示

                foreach (var file in files)
                {
                    StackPanel sp = new StackPanel();
                    sp.Orientation = Orientation.Horizontal;
                    ImageSource img = new BitmapImage(new Uri("pack://application:,,,/icons/fileIcon.png", UriKind.RelativeOrAbsolute));

                    listView.Items.Add(new FileItem
                    {
                        FileName = Path.GetFileName(file),
                        FileIcon = img,
                        FullPath = file
                    });
                }
            }
            catch (UnauthorizedAccessException)
            {
                listView.Items.Add("（アクセスが拒否されました）");
            }
            catch (Exception ex)
            {
                MessageBox.Show($"ファイル読み込みエラー: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        /// <summary>
        /// リストビューをリフレッシュする
        /// </summary>
        private void RefreshListViews()
        {
            LoadFiles(_currentLeftPath, leftListView);
            LoadFiles(_currentRightPath, rightListView);
        }

        //==============================================================
        // ドラッグ＆ドロップ処理
        //==============================================================

        private void ListView_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Console.WriteLine("1");
            // (1) クリックされた要素（ImageやTextBlock）から親をたどって ListViewItem を見つける
            DependencyObject dep = (DependencyObject)e.OriginalSource;
            while ((dep != null) && !(dep is ListViewItem))
            {
                // VisualTreeHelper を使うため、using System.Windows.Media; が必要
                dep = VisualTreeHelper.GetParent(dep);
            }
            Console.WriteLine("2");
            // ListViewItem が見つからなかった場合 (スクロールバーなどをクリック)
            if (dep == null) return;
            Console.WriteLine("3");
            ListViewItem item = (ListViewItem)dep;

            // (2) ListViewItem の DataContext (バインドされている FileItem) を取得
            FileItem selectedFile = item.DataContext as FileItem;

            if (selectedFile == null)
            {
                Console.WriteLine("D&B失敗");
                return; // 何らかの理由で FileItem が取得できない
            }

            // (3) FileItem から FullPath を取得
            string fullPath = selectedFile.FullPath;

            // (4) パスの有効性をチェック (ダミーアイテム「アクセス拒否」などは FullPath が null なのでドラッグしない)
            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                return;
            }

            // (5) ドラッグ操作を開始
            ListView listView = sender as ListView;
            DataObject data = new DataObject(DataFormats.FileDrop, new string[] { fullPath });
            DragDrop.DoDragDrop(listView, data, DragDropEffects.Move);
        }

        private void ListView_Drop(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                string[] files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files == null || files.Length == 0) return;

                string sourceFullPath = files[0]; // 今回は単一ファイルのみ想定
                string sourceFileName = Path.GetFileName(sourceFullPath);

                ListView destinationListView = sender as ListView;
                string destinationPath = GetPathFromListView(destinationListView);

                string destinationFullPath = Path.Combine(destinationPath, sourceFileName);

                try
                {
                    // ファイル移動
                    File.Move(sourceFullPath, destinationFullPath);

                    // 両方のビューをリフレッシュ
                    RefreshListViews();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"ファイルの移動に失敗しました: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        /// <summary>
        /// 指定されたListViewが担当する現在のパスを取得
        /// </summary>
        private string GetPathFromListView(ListView listView)
        {
            return (listView == leftListView) ? _currentLeftPath : _currentRightPath;
        }

        //==============================================================
        // 右クリックメニュー (削除)
        //==============================================================

        private void DeleteMenuItem_Click(object sender, RoutedEventArgs e)
        {
            MenuItem menuItem = sender as MenuItem;
            ContextMenu contextMenu = menuItem.Parent as ContextMenu;
            ListView listView = contextMenu.PlacementTarget as ListView;

            if (listView == null || listView.SelectedItem == null) return;

            FileItem selectedFile = (FileItem)listView.SelectedItem;
            string fullPath = selectedFile.FullPath;
            string fileName = selectedFile.FileName;

            if (string.IsNullOrEmpty(fullPath) || !File.Exists(fullPath))
            {
                MessageBox.Show("無効なファイルです。", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (MessageBox.Show($"{fileName} を本当に削除しますか？", "確認", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            {
                try
                {
                    File.Delete(fullPath);
                    // 削除した側のビューをリフレッシュ
                    LoadFiles(GetPathFromListView(listView), listView);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"ファイルの削除に失敗しました: {ex.Message}", "エラー", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}