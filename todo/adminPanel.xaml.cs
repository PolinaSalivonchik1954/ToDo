using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Cryptography;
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
    /// Логика взаимодействия для adminPanel.xaml
    /// </summary>
    public partial class adminPanel : Window
    {
        private string connstring = "server=localhost;uid=root;pwd=root;database=todo";

        private string currentUserStatus;   // "admin" или "superadmin"
        private int currentUserId;
        public adminPanel(string status, int userId)
        {
            
            InitializeComponent();
            currentUserStatus = status;
            currentUserId = userId;
        }
        private static (string Hash, string Salt) HashPassword(string plainPassword)
        {
            byte[] salt = RandomNumberGenerator.GetBytes(16);

            byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
                plainPassword,
                salt,
                600_000,
            HashAlgorithmName.SHA256,

            32);

            return (
                Convert.ToBase64String(hash),
                Convert.ToBase64String(salt)
            );
        }

        private static bool VerifyPassword(
        string plainPassword,
        string savedHash,

        string savedSalt)
        {
            byte[] salt = Convert.FromBase64String(savedSalt);
            byte[] expectedHash = Convert.FromBase64String(savedHash);

            byte[] actualHash = Rfc2898DeriveBytes.Pbkdf2(
            plainPassword,
            salt,
            600_000,
            HashAlgorithmName.SHA256,
            32);

            return CryptographicOperations.FixedTimeEquals(actualHash, expectedHash);
        }

        private void Button_Click(object sender, RoutedEventArgs e)
        {
            string login = nameTxt.Text.Trim();
            string password = hashTxt.Text;   // ← если это PasswordBox, то .Password

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                MessageBox.Show("Введите логин и пароль.");
                return;
            }

            // Определяем статус нового пользователя
            string newStatus;
            if (currentUserStatus == "superadmin")
            {
                newStatus = string.IsNullOrWhiteSpace(statusTxt.Text)
                    ? "user"
                    : statusTxt.Text.Trim();
            }
            else
            {
                newStatus = "user"; // обычный админ может создавать только юзеров
            }

            // Хэшируем пароль
            var (hash, salt) = HashPassword(password);

            using var conn = new MySqlConnection(connstring);
            conn.Open();

            string sql = "INSERT INTO users (username, passHash, passSalt, status) " +
                         "VALUES (@login, @hash, @salt, @status)";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@login", login);
            cmd.Parameters.AddWithValue("@hash", hash);
            cmd.Parameters.AddWithValue("@salt", salt);
            cmd.Parameters.AddWithValue("@status", newStatus);
            cmd.ExecuteNonQuery();

            LoadUsers();
            ClearFields();
           

        }
        private void LoadUsers()
        {
            using var conn = new MySqlConnection(connstring);
            conn.Open();

            string sql = currentUserStatus == "superadmin"
                ? "SELECT ID, username, passHash, passSalt, status FROM users ORDER BY ID"
                : "SELECT ID, username, passHash, passSalt, status FROM users WHERE status = 'user' ORDER BY ID";

            using var cmd = new MySqlCommand(sql, conn);
            using var adapter = new MySqlDataAdapter(cmd);
            var table = new DataTable();
            adapter.Fill(table);

            userGrid.ItemsSource = table.DefaultView;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            bool isSuperAdmin = currentUserStatus == "superadmin";

            // Показываем блок статуса только суперадмину
            statusTxt.Visibility = isSuperAdmin
                ? Visibility.Visible
                : Visibility.Collapsed;
            statusLbl.Visibility = isSuperAdmin
               ? Visibility.Visible
               : Visibility.Collapsed;


            // Поле редактируемое только суперадмину (на случай, если сделаешь видимым для всех)
            statusTxt.IsReadOnly = !isSuperAdmin;
            statusTxt.IsEnabled = isSuperAdmin;

            LoadUsers();
            ClearFields();

        }

        private void userGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ClearFields();
            if (userGrid.SelectedItem is DataRowView row)
            {
                nameTxt.Text = row["username"]?.ToString() ?? "";
                hashTxt.Text = row["passHash"]?.ToString() ?? "";

                if (statusTxt.Visibility == Visibility.Visible)
                {
                    statusTxt.Text = row["status"]?.ToString() ?? "";
                }
                else
                {
                    statusTxt.Text = "";
                }
            }
        }

        private void saveButton_Click(object sender, RoutedEventArgs e)
        {
            if (userGrid.SelectedItem is not DataRowView row)
            {
                MessageBox.Show("Выберите пользователя.");
                return;
            }

            int id = Convert.ToInt32(row["ID"]);
            string login = nameTxt.Text.Trim();
            string passwordField = hashTxt.Text;   // ← .Password для PasswordBox

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(passwordField))
            {
                MessageBox.Show("Введите логин и пароль.");
                return;
            }

            string oldHash = row["passHash"]?.ToString() ?? "";
            string oldSalt = row["passSalt"]?.ToString() ?? "";

            string newHash, newSalt;
            if (passwordField == oldHash)
            {
                // пароль не менялся — оставляем как было
                newHash = oldHash;
                newSalt = oldSalt;
            }
            else
            {
                // введён новый пароль — хэшируем
                (newHash, newSalt) = HashPassword(passwordField);
            }

            using var conn = new MySqlConnection(connstring);
            conn.Open();

            string sql;
            if (currentUserStatus == "superadmin")
            {
                sql = "UPDATE users SET username=@login, passHash=@hash, passSalt=@salt, status=@status WHERE ID=@id";
            }
            else
            {
                sql = "UPDATE users SET username=@login, passHash=@hash, passSalt=@salt WHERE ID=@id";
            }

            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@login", login);
            cmd.Parameters.AddWithValue("@hash", newHash);
            cmd.Parameters.AddWithValue("@salt", newSalt);
            cmd.Parameters.AddWithValue("@id", id);

            if (currentUserStatus == "superadmin")
            {
                string newStatus = string.IsNullOrWhiteSpace(statusTxt.Text)
                    ? (row["status"]?.ToString() ?? "user")
                    : statusTxt.Text.Trim();
                cmd.Parameters.AddWithValue("@status", newStatus);
            }

            cmd.ExecuteNonQuery();

            LoadUsers();
            ClearFields();
        }
        private void ClearFields()
        {
            nameTxt.Text = "";
            hashTxt.Text = "";    // ← .Password = "" для PasswordBox
            statusTxt.Text = "";
        }

        private void deleteButton_Click(object sender, RoutedEventArgs e)
        {
            if (userGrid.SelectedItem is not DataRowView row)
            {
                MessageBox.Show("Выберите пользователя.");
                return;
            }

            int id = Convert.ToInt32(row["ID"]);

            if (id == currentUserId)
            {
                MessageBox.Show("Нельзя удалить самого себя.");
                return;
            }

            string targetStatus = row["status"]?.ToString() ?? "";
            if (currentUserStatus != "superadmin" && targetStatus != "user")
            {
                MessageBox.Show("Недостаточно прав для удаления этого пользователя.");
                return;
            }

            if (MessageBox.Show(
                $"Удалить пользователя \"{row["username"]}\"?",
                "Подтверждение",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;

            using var conn = new MySqlConnection(connstring);
            conn.Open();

            string sql = "DELETE FROM users WHERE ID = @id";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();

            LoadUsers();
            ClearFields();
        }
    }
}
