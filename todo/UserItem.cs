using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace todo
{
    public class UserItem
    {
        public int Id { get; set; }
        public string Username { get; set; } = "";
        public string Status { get; set; } = "";
        public override string ToString() => $"{Username} ({Status})";
    }
}
