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
using MySql.Data.MySqlClient;
using System.Security.Cryptography;

namespace todo
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            conectopen();
           
        }
        public string connstring = "server=localhost;uid=root;pwd=root;database=todo";
        public MySqlConnection conn = new();
        private int userId;
        private string userStatus;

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

            if (string.IsNullOrWhiteSpace(login.Text) || string.IsNullOrWhiteSpace(password.Text))
            {
                MessageBox.Show("Введите логин и пароль.");
                return;
            }

            string sql = "SELECT Id, username, passHash, passSalt, status FROM `todo`.`users` WHERE username = @username;";

            using var command = new MySqlCommand(sql, conn);
            command.Parameters.AddWithValue("@username", login.Text);

            using var reader = command.ExecuteReader();

            if (!reader.Read())
            {
                MessageBox.Show("Неверный логин или пароль.");
                return;
            }

            userId = reader.GetInt32("Id");
            string savedHash = reader.GetString("passHash");
            string savedSalt = reader.GetString("passSalt");
            userStatus = reader.GetString("status");

            if (!VerifyPassword(password.Text, savedHash, savedSalt))
            {
                MessageBox.Show("Неверный логин или пароль.");
                return;
            }

            MessageBox.Show("Вы успешно авторизовались.");

            // Закрываем reader до открытия нового окна
            reader.Close();

            // Всегда открываем todoWindow, передаём статус
            var todo = new todoWindow(userId, userStatus);
            todo.Show();
            Application.Current.MainWindow = todo;
            this.Close();
        }

        private void conectopen()
        {
            try
            {
                conn.ConnectionString = connstring;
                conn.Open();
            }
            catch (MySql.Data.MySqlClient.MySqlException ex) { MessageBox.Show(ex.Message); }

        }

    }
}