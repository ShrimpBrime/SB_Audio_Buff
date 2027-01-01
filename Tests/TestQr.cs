using System;
using System.Drawing;
using System.Security.Cryptography;

namespace SBAB
{
    internal static class TestQr
    {
        private static readonly string[][] Vectors = new[]
        {
            new[] { "http://10.0.0.1:1/0123456789abcdef/", "bcdb2ad9e06c58779e0324cf95b22946230de4221f931d412298db5f6c763cbf", "db7230cc89c6c3882c60b329f020a01e30e44316a427619a8e9dd8268455058d", "3ae8e47e372d51cc19e05ce083d0718cf1cd15f05a8c9c1f55f1a6110bd80c6e", "a65c15ac727ad08c7c1b43f8ea37bba1d228853ba281eae9dcf3060bbdff2c9f", "54e313d00e17f5d340c14d995a3809faa18a90aea651114e826ef5086a32cb5e", "aed24a7b2eefc4a5df7cb2200930a73fd2646a76ee40f9f69a7ceb42abb570b4", "734116fc9355907118c19af73154c51fdb40df4cc6ce9df5914b2d38fa7f20b4", "9c50e8371cdafe5c0e1190098664574587a0ae162835beb82c8a8b117be338e4" },
            new[] { "http://192.168.100.255:65535/abcdef0123456789/", "683c4a5afe1132189dff84ff2bd5e72d4b80b2e6b96a64c67bb8576cb1e8facd", "f3aafb6f86843e3eb2cfc6b64042209dba7dbba8d5d1cbd3b4e6c8e4595bc405", "2978483e80170da857314b8c2976aa424c3fc925e4a103edd2ae574a33a45f15", "27e24783401923ff21f82c58192478f2f39933d8f8b5caa58848da9485160280", "05218fc3a3b04d1cf1654eacc33fa99660220cf807927bdbb75a1e01f835796e", "01aec99fdaba06e41524b65c7cfedc94c892ebf33338e10f4e7b007040c0a302", "529653b4ef264ff3cad790c594d096a3de3bba356bbbf657f449128049556eb3", "a2239898012e9cb0bb8ae359e4f43d3e8523d29a3d2f18f1066b97736cea8ca7" },
            new[] { "http://172.16.254.254:49152/0000000000000000/", "22c7fc98d726e252ce0675098d40c5a046138d1a1654658ae2119715f1b0b65c", "ccf5ef60571ebce33a80d42eba925f21dddd986d411473837e7f0f7ef2bac507", "2e3d22ac4648de0ca0c0e739ecaedb11f225f420e880619ef39075c6f1e406f0", "90a99d978708b81682cab09cb3f6225826073edc7c08eff588d2a806cf5d1d85", "c63919b9d1ae1041251e0b5cedf138588464519a0b7b87ef16744aac6498ea09", "5e9eb3b17ed083ec79945000fe1126a83ab48eea664676372346977a8193e49e", "6e9dfbe7f5cf3454ce6ecdaa78b28a9962cebc36c911707cae40e0d4f7a911a2", "5a8b15cc8c7f2495716ef1ebcbcefc41b8f28dcfcf4d96faec638c1b705d32ac" },
            new[] { "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "b5ad162bcf833da02d3531aac2cd68ef3e7a7334432cbbe80d2bf4abafa049b2", "f4a4d671f28009518323f3c0dcf1d7282e2c44954dde857826b318140eabb26c", "db9449ca72c595778bd45499a1b708009d475ca763042028830dbb74a6e57181", "6d5ec058fb35a70be50fadb9e9bbe5fd41471b762c86f17bf0dd623d7f216db3", "01f3eab694e1701c64468a12992bb8ff990edfca904e62a017f67e5b591562d8", "fb49d800d0e5d43cfede3ed3fec403963db896e84305a791ab1d5e628507c7c5", "e0c0272bf33879d5b1c44b12b053f1c621a1208964c9669a48ab29932f584c55", "1fe2e9e9c89ddcb5e7e29c5ed37fe684671f4e5df9dd144525bf7925ed548b42" }
        };

        private static string Hash(bool[,] modules)
        {
            byte[] data = new byte[PhoneQr.Size * PhoneQr.Size];
            for (int y = 0; y < PhoneQr.Size; y++)
                for (int x = 0; x < PhoneQr.Size; x++)
                    data[y * PhoneQr.Size + x] = modules[x, y] ? (byte)1 : (byte)0;
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        private static int Main()
        {
            try
            {
                foreach (string[] vector in Vectors)
                {
                    for (int mask = 0; mask < 8; mask++)
                        if (Hash(PhoneQr.EncodeMatrix(vector[0], mask)) != vector[mask + 1])
                            throw new Exception("Reference mismatch for mask " + mask);
                    using (Bitmap image = PhoneQr.Create(vector[0]))
                    {
                        if (image.Width != 205 || image.Height != 205) throw new Exception("QR image dimensions.");
                        var modules = new bool[33, 33];
                        for (int y = 0; y < 205; y++)
                            for (int x = 0; x < 205; x++)
                            {
                                bool white = image.GetPixel(x, y).ToArgb() == Color.White.ToArgb();
                                bool black = image.GetPixel(x, y).ToArgb() == Color.Black.ToArgb();
                                if (!white && !black) throw new Exception("Unexpected antialiasing.");
                                if (x < 20 || y < 20 || x >= 185 || y >= 185)
                                {
                                    if (!white) throw new Exception("Quiet zone is not white.");
                                }
                                else if (x % 5 == 0 && y % 5 == 0) modules[x / 5 - 4, y / 5 - 4] = black;
                            }
                        string hash = Hash(modules);
                        if (Array.IndexOf(vector, hash) < 1) throw new Exception("Rendered matrix mismatch.");
                    }
                }
                bool capacityRejected = false;
                try { PhoneQr.EncodeMatrix(new string('x', 63), 0); }
                catch (ArgumentException) { capacityRejected = true; }
                if (!capacityRejected) throw new Exception("Oversize payload was not rejected.");
                Console.WriteLine("PASS: 32 reference matrices and 4 rendered QR codes.");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
