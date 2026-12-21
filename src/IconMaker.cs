using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;

namespace RobloxHub
{
    static class IconMaker
    {
        static void Main(string[] a)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 128, 256 }; var png = new List<byte[]>();
            foreach (int n in sizes) using (var b = Look.Logo(n)) using (var m = new MemoryStream()) { b.Save(m, ImageFormat.Png); png.Add(m.ToArray()); }
            using (var w = new BinaryWriter(File.Create(a[0])))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length); int at = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] % 256)); w.Write((byte)(sizes[i] % 256)); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(png[i].Length); w.Write(at); at += png[i].Length;
                }
                foreach (var p in png) w.Write(p);
            }
        }
    }
}
