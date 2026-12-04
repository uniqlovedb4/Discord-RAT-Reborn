using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace builder
{
    internal static class Program
    {
        /// <summary>
        /// Application entry point. The dnlib resolver is registered before any form is built, so a
        /// single-file release works without a loose <c>dnlib.dll</c> beside the executable.
        /// </summary>
        [STAThread]
        private static void Main()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbedded;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }

        /// <summary>
        /// Loads dnlib from the embedded resource when the loader cannot find it on disk. Anything
        /// else is left to the default probing path.
        /// </summary>
        private static Assembly ResolveEmbedded(object sender, ResolveEventArgs args)
        {
            if (!string.Equals(new AssemblyName(args.Name).Name, "dnlib", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            using (Stream stream = Assembly.GetExecutingAssembly()
                .GetManifestResourceStream("builder.dnlib.dll"))
            {
                if (stream == null)
                {
                    return null;
                }
                byte[] image = new byte[stream.Length];
                int read = 0;
                while (read < image.Length)
                {
                    int chunk = stream.Read(image, read, image.Length - read);
                    if (chunk <= 0)
                    {
                        break;
                    }
                    read += chunk;
                }
                return Assembly.Load(image);
            }
        }
    }
}
