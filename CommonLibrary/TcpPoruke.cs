using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;

namespace CommonLibrary
{
    // TCP je tok bajtova: jedan Receive ne mora da primi tacno jednu poruku.
    // Zato se svaka poruka zavrsava znakom '\n', a primljeni bajtovi se skupljaju
    // dok poruka ne stigne cela. Visak (pocetak sledece poruke) se cuva za sledeci poziv.
    public static class TcpPoruke
    {
        const byte KRAJ_PORUKE = (byte)'\n';

        // Neobradjeni primljeni bajtovi, posebno za svaku uticnicu
        static Dictionary<Socket, List<byte>> ostaci = new Dictionary<Socket, List<byte>>();

        public static void Posalji(Socket socket, string poruka)
        {
            byte[] podaci = Encoding.UTF8.GetBytes(poruka + "\n");
            int poslato = 0;

            // Send ne mora da posalje sve bajtove odjednom
            while (poslato < podaci.Length)
            {
                poslato += socket.Send(podaci, poslato, podaci.Length - poslato, SocketFlags.None);
            }
        }

        // Vraca jednu celu poruku (bez '\n'), ili null ako je druga strana zatvorila vezu
        public static string Primi(Socket socket)
        {
            List<byte> ostatak;
            if (!ostaci.TryGetValue(socket, out ostatak))
            {
                ostatak = new List<byte>();
                ostaci[socket] = ostatak;
            }

            byte[] buffer = new byte[Konstante.VELICINA_BAFERA];

            while (true)
            {
                int kraj = ostatak.IndexOf(KRAJ_PORUKE);
                if (kraj >= 0)
                {
                    string poruka = Encoding.UTF8.GetString(ostatak.ToArray(), 0, kraj);
                    ostatak.RemoveRange(0, kraj + 1);
                    return poruka;
                }

                int brBajta = socket.Receive(buffer);
                if (brBajta == 0)
                {
                    Zaboravi(socket);
                    return null;
                }

                for (int i = 0; i < brBajta; i++)
                {
                    ostatak.Add(buffer[i]);
                }
            }
        }

        // Poziva se kada se uticnica zatvara
        public static void Zaboravi(Socket socket)
        {
            ostaci.Remove(socket);
        }
    }
}
