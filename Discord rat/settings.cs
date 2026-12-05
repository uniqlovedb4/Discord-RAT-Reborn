using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Discord_rat
{
    class settings
    {
        public static string Bottoken = "";
        public static string Guildid = "";
        /// <summary>
        /// "1" when the builder's "Allow VM" box was checked. Read before the RAT_ALLOW_VM
        /// environment variable, so a test build runs in a VM without an env var.
        /// </summary>
        public static string AllowVm = "";
    }
}
