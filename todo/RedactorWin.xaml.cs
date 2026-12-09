using MySql.Data.MySqlClient;
using System;
using System.Collections.Generic;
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
    /// Логика взаимодействия для RedactorWin.xaml
    /// </summary>
    public partial class RedactorWin : Window
    {
        private int _noteId;
        private int _userId;
        private string connstring = "server=localhost;uid=root;pwd=root;database=todo";

        public RedactorWin(int noteId, int userId)
        {
            InitializeComponent();
            _noteId = noteId;
            _userId = userId;
            LoadNote();
        }
        private void LoadNote()
        {
            using var conn = new MySqlConnection(connstring);
            conn.Open();
            string sql = "SELECT Title, Content FROM notes WHERE Id = @id AND UserId = @userId";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@id", _noteId);
            cmd.Parameters.AddWithValue("@userId", _userId);
            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                txtTitle.Text = reader.GetString("Title");
                txtContext.Text = reader.GetString("Content");
            }
        }

        private void saveButton_Click(object sender, RoutedEventArgs e)
        {
            using var conn = new MySqlConnection(connstring);
            conn.Open();
            string sql = "UPDATE notes SET Title = @title, Content = @content WHERE Id = @id AND UserId = @userId";
            using var cmd = new MySqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@title", txtTitle.Text);
            cmd.Parameters.AddWithValue("@content", txtContext.Text);
            cmd.Parameters.AddWithValue("@id", _noteId);
            cmd.Parameters.AddWithValue("@userId", _userId);
            cmd.ExecuteNonQuery();

            MessageBox.Show("Сохранено!");
            this.Close();
        }
    }
}
