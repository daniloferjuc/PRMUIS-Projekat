using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;

namespace CommonLibrary
{
    // Svaka TCP poruka se zavrsava znakom '\n'
    public static class TcpPoruke
    {
        const byte KRAJ_PORUKE = (byte)'\n';

        // Primljeni bajtovi koji jos nisu cela poruka
        static Dictionary<Socket, List<byte>> ostaci = new Dictionary<Socket, List<byte>>();

        // Neposlati bajtovi za svaku uticnicu
        static Dictionary<Socket, List<byte>> neposlato = new Dictionary<Socket, List<byte>>();

        // Blokirajuce slanje, koristi ga klijent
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

        // Neblokirajuce slanje: poruka ide u red i salje se koliko moze
        public static void DodajZaSlanje(Socket socket, string poruka)
        {
            List<byte> red;
            if (!neposlato.TryGetValue(socket, out red))
            {
                red = new List<byte>();
                neposlato[socket] = red;
            }
            red.AddRange(Encoding.UTF8.GetBytes(poruka + "\n"));
            NastaviSlanje(socket);
        }

        // Salje iz reda dok Poll javlja da moze
        public static void NastaviSlanje(Socket socket)
        {
            List<byte> red;
            if (!neposlato.TryGetValue(socket, out red))
                return;

            while (red.Count > 0 && socket.Poll(0, SelectMode.SelectWrite))
            {
                int velicina = Math.Min(red.Count, Konstante.VELICINA_BAFERA);
                int poslato;
                try
                {
                    poslato = socket.Send(red.GetRange(0, velicina).ToArray(), 0, velicina, SocketFlags.None);
                }
                catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock)
                {
                    return;   // bafer pun, nastavak kasnije
                }
                red.RemoveRange(0, poslato);
            }

            if (red.Count == 0)
                neposlato.Remove(socket);
        }

        public static bool ImaNeposlatih(Socket socket)
        {
            return neposlato.ContainsKey(socket);
        }

        // Neblokirajuci prijem: vraca cele poruke, null ako je veza zatvorena
        public static List<string> PrimiDostupne(Socket socket)
        {
            List<byte> ostatak;
            if (!ostaci.TryGetValue(socket, out ostatak))
            {
                ostatak = new List<byte>();
                ostaci[socket] = ostatak;
            }

            List<string> poruke = new List<string>();
            byte[] buffer = new byte[Konstante.VELICINA_BAFERA];

            int brBajta;
            try
            {
                brBajta = socket.Receive(buffer);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.WouldBlock)
            {
                return poruke;
            }

            if (brBajta == 0)
            {
                Zaboravi(socket);
                return null;
            }

            for (int i = 0; i < brBajta; i++)
            {
                ostatak.Add(buffer[i]);
            }

            int kraj;
            while ((kraj = ostatak.IndexOf(KRAJ_PORUKE)) >= 0)
            {
                poruke.Add(Encoding.UTF8.GetString(ostatak.ToArray(), 0, kraj));
                ostatak.RemoveRange(0, kraj + 1);
            }

            return poruke;
        }

        // Blokirajuci prijem jedne poruke, null ako je veza zatvorena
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
            neposlato.Remove(socket);
        }
    }
}
