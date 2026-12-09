using MySql.Data.MySqlClient;
using Org.BouncyCastle.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace todo
{
    /// <summary>
    /// Логика взаимодействия для todoWindow.xaml
    /// </summary>
    public partial class todoWindow : Window
    {
        public int CurrentUserId { get; set; }
        public ObservableCollection<Note> Notes { get; set; } = new();
        private string connstring = "server=localhost;uid=root;pwd=root;database=todo";
        private int userId;
        private string userStatus;
        public todoWindow(int userId, string status)
        {
            InitializeComponent();

            this.CurrentUserId = userId;
            this.userStatus = status;

           
            buttonAdmin.Visibility =
                (status == "admin"|| status == "superadmin")
                    ? Visibility.Visible
                    : Visibility.Collapsed;

          

            LoadNotes();
        }
        private void LoadNotes()
        {
            Notes.Clear();
            using var conn = new MySqlConnection(connstring);
            conn.Open();

            // Добавили IsDone в SELECT
            string sql = "SELECT Id, Title, Content, IsDone FROM notes WHERE UserId = @userId ORDER BY Id DESC";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@userId", CurrentUserId);
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                Notes.Add(new Note
                {
                    Id = reader.GetInt32("Id"),
                    Title = reader.GetString("Title"),
                    Content = reader.GetString("Content"),
                    IsDone = reader.GetBoolean("IsDone") // <-- Читаем новый флаг
                });
            }
            todoBox.ItemsSource = Notes;
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            using var conn = new MySqlConnection(connstring);
            conn.Open();
            string sql = "INSERT INTO notes (Title, Content, UserId, CreatedAt) VALUES ('Новая заметка', '', @userId, CURDATE()); SELECT LAST_INSERT_ID();";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@userId", CurrentUserId);

            // Получаем ID только что созданной заметки
            int newNoteId = Convert.ToInt32(cmd.ExecuteScalar());

            // 2. Открываем окно редактирования для новой заметки
            var editWindow = new RedactorWin(newNoteId, CurrentUserId);
            editWindow.ShowDialog();

            // 3. Обновляем список после закрытия окна
            LoadNotes();
        }

        private void todoBox_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // Проверяем, что кликнули именно по заметке
            if (todoBox.SelectedItem is Note selectedNote)
            {
                // Открываем редактор с ID заметки и ID пользователя
                var editWindow = new RedactorWin(selectedNote.Id, CurrentUserId);
                editWindow.ShowDialog();

                // Обновляем список после закрытия редактора (вдруг заголовок изменили)
                LoadNotes();
            }
        }

        private void Button_Click_1(object sender, RoutedEventArgs e)
        {
            if (todoBox.SelectedItem is Note selectedNote)
            {
                if (MessageBox.Show($"Удалить заметку \"{selectedNote.Title}\"?", "Подтверждение",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    using var conn = new MySqlConnection(connstring);
                    conn.Open();
                    string sql = "DELETE FROM notes WHERE Id = @id AND UserId = @userId";
                    using var cmd = new MySqlCommand(sql, conn);
                    cmd.Parameters.AddWithValue("@id", selectedNote.Id);
                    cmd.Parameters.AddWithValue("@userId", CurrentUserId);
                    cmd.ExecuteNonQuery();

                    LoadNotes(); // Обновляем список
                }
            }
            else
            {
                MessageBox.Show("Выберите заметку для удаления.");
            }
        }

        private void CheckBox_Click(object sender, RoutedEventArgs e)
        {
            // Получаем чекбокс, по которому кликнули
            var checkBox = sender as CheckBox;
            if (checkBox == null) return;

            // Получаем заметку, к которой привязан этот чекбокс
            var note = checkBox.DataContext as Note;
            if (note == null) return;

            // Обновляем статус в базе данных
            using var conn = new MySqlConnection(connstring);
            conn.Open();
            string sql = "UPDATE notes SET IsDone = @isDone WHERE Id = @id AND UserId = @userId";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@isDone", note.IsDone); // Берем текущее состояние (после клика)
            cmd.Parameters.AddWithValue("@id", note.Id);
            cmd.Parameters.AddWithValue("@userId", CurrentUserId);
            cmd.ExecuteNonQuery();
        }

        private void buttonAdmin_Click(object sender, RoutedEventArgs e)
        {
            adminPanel adminPanel = new adminPanel(userStatus, CurrentUserId);
            adminPanel.Show();
        }
    }
}
