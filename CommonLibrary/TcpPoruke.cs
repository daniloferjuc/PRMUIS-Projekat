using System;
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

        // Bajtovi koji jos nisu poslati, posebno za svaku neblokirajucu uticnicu (zadatak 6)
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

        // Za neblokirajuce uticnice (zadatak 6): poruka se dodaje u red za slanje te uticnice
        // i odmah se salje koliko moze. Ako je bafer za slanje pun, ostatak ceka u redu,
        // a slanje se nastavlja pozivom NastaviSlanje kada Poll javi da je uticnica spremna za pisanje.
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

        // Salje sto vise bajtova iz reda, bez cekanja: pre svakog dela se pita Poll(0) da li
        // uticnica moze da primi jos podataka. Ako ne moze, ostatak ceka sledeci prolaz petlje.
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
                    return;   // bafer je pun, ostatak se salje u nekom od sledecih prolaza petlje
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

        // Za neblokirajuce uticnice (zadatak 6): poziva se tek kada Poll javi da uticnica ima podatke.
        // Prima ono sto je stiglo (jedan Receive) i vraca sve poruke koje su sada cele.
        // Ako poruka jos nije stigla cela, vraca praznu listu, a pocetak poruke ceka u ostatku.
        // Vraca null ako je druga strana zatvorila vezu.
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
                return poruke;   // nema podataka, nista se ne ceka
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

        // Vraca jednu celu poruku (bez '\n'), ili null ako je druga strana zatvorila vezu.
        // Blokirajuci prijem, koristi ga klijent.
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
