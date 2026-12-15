using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using CommonLibrary;

namespace Klijent
{
    internal class Klijent
    {
        static int mojId;

        // Adresa serverske INFO (UDP) uticnice
        static EndPoint serverUdpEP;

        // Ponavlja unos dok se ne unese ispravna IPv4 adresa (Enter = 127.0.0.1)
        static IPAddress UnesiAdresuServera()
        {
            while (true)
            {
                Console.Write("IP adresa servera (Enter za 127.0.0.1): ");
                string unos = (Console.ReadLine() ?? "").Trim();
                if (unos == "")
                {
                    return IPAddress.Loopback;
                }

                IPAddress adresa;
                if (IPAddress.TryParse(unos, out adresa) && adresa.AddressFamily == AddressFamily.InterNetwork)
                {
                    return adresa;
                }

                Console.WriteLine("Neispravna IPv4 adresa, pokusajte ponovo.");
            }
        }

        static void Main(string[] args)
        {
            #region Povezivanje i prijava

            IPAddress serverIP = UnesiAdresuServera();

            Socket tcpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPEndPoint serverEP = new IPEndPoint(serverIP, Konstante.TCP_PORT);

            try
            {
                tcpSocket.Connect(serverEP);
                Console.WriteLine($"Povezan sa serverom {serverEP}.");

                TcpPoruke.Posalji(tcpSocket, Konstante.PRIJAVA);

                string odgovor = TcpPoruke.Primi(tcpSocket);
                if (odgovor == null)
                {
                    Console.WriteLine("Server je zatvorio vezu.");
                    tcpSocket.Close();
                    return;
                }

                // Odgovor je oblika "ID|12345"
                string[] delovi = odgovor.Split(Konstante.SEPARATOR);
                if (delovi.Length != 2 || delovi[0] != Konstante.ID)
                {
                    Console.WriteLine($"Neocekivan odgovor servera: {odgovor}");
                    tcpSocket.Close();
                    return;
                }

                mojId = int.Parse(delovi[1]);
                Console.WriteLine($"Uspesna prijava. Vas identifikacioni broj je {mojId}.");
            }
            catch (SocketException ex)
            {
                Console.WriteLine($"Greska pri povezivanju: {ex.Message}");
                tcpSocket.Close();
                Console.ReadKey();
                return;
            }

            // Za svaki UDP upit se pravi nova uticnica (vidi PosaljiUdpUpit)
            serverUdpEP = new IPEndPoint(serverIP, Konstante.UDP_PORT);

            #endregion

            #region Meni

            while (true)
            {
                Console.WriteLine("\n[1] proveri da li postoji knjiga   [2] lista dostupnih knjiga   [0] izlaz");
                Console.Write("Izbor: ");
                string izbor = (Console.ReadLine() ?? "0").Trim();

                if (izbor == "0") break;

                try
                {
                    switch (izbor)
                    {
                        case "1":
                            ProveriKnjigu();
                            break;
                        case "2":
                            PreuzmiListuKnjiga();
                            break;
                        default:
                            Console.WriteLine("Nepostojeca opcija.");
                            break;
                    }
                }
                catch (SocketException ex)
                {
                    if (ex.SocketErrorCode == SocketError.TimedOut)
                        Console.WriteLine("Server nije odgovorio na vreme.");
                    else
                        Console.WriteLine($"Greska u komunikaciji: {ex.Message}");
                }
                catch (SerializationException)
                {
                    Console.WriteLine("Primljen je neispravan odgovor servera.");
                }
            }

            #endregion

            #region Zatvaranje

            Console.WriteLine("Klijent zavrsava sa radom.");
            tcpSocket.Shutdown(SocketShutdown.Both);
            tcpSocket.Close();

            #endregion
        }

        #region UDP upiti (zadatak 3)

        // Salje upit i vraca primljene bajtove odgovora.
        // Za svaki upit se pravi nova uticnica (novi port), pa zakasneli odgovor na neki
        // prethodni upit nikada ne moze biti procitan kao odgovor na ovaj.
        static byte[] PosaljiUdpUpit(string zahtev)
        {
            using (Socket udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp))
            {
                udpSocket.ReceiveTimeout = 3000;   // ako odgovor ne stigne za 3 s, upit je neuspesan

                udpSocket.SendTo(Encoding.UTF8.GetBytes(zahtev), serverUdpEP);

                // Najveca moguca velicina UDP poruke, jer lista knjiga moze biti velika
                byte[] buffer = new byte[65507];
                EndPoint posiljaocEP = new IPEndPoint(IPAddress.Any, 0);
                int brBajta = udpSocket.ReceiveFrom(buffer, ref posiljaocEP);

                byte[] odgovor = new byte[brBajta];
                Array.Copy(buffer, odgovor, brBajta);
                return odgovor;
            }
        }

        // Da li je odgovor tekstualna greska servera ("GRESKA|opis")
        static bool JeGreska(byte[] odgovor, out string opis)
        {
            string tekst = Encoding.UTF8.GetString(odgovor);
            string prefiks = Konstante.GRESKA + Konstante.SEPARATOR;
            opis = tekst.StartsWith(prefiks) ? tekst.Substring(prefiks.Length) : null;
            return opis != null;
        }

        static void ProveriKnjigu()
        {
            Console.Write("Naslov: ");
            string naslov = (Console.ReadLine() ?? "").Trim();
            Console.Write("Autor: ");
            string autor = (Console.ReadLine() ?? "").Trim();

            string zahtev = $"{Konstante.PROVERA}{Konstante.SEPARATOR}{mojId}{Konstante.SEPARATOR}{naslov}{Konstante.SEPARATOR}{autor}";
            byte[] primljeno = PosaljiUdpUpit(zahtev);
            string[] odgovor = Encoding.UTF8.GetString(primljeno).Split(Konstante.SEPARATOR);

            switch (odgovor[0])
            {
                case Konstante.DOSTUPNA:
                    Console.WriteLine($"Knjiga je dostupna, slobodnih primeraka: {odgovor[1]}.");
                    break;
                case Konstante.NEDOSTUPNA:
                    Console.WriteLine("Knjiga postoji, ali trenutno nema slobodnih primeraka.");
                    break;
                case Konstante.NE_POSTOJI:
                    Console.WriteLine("Knjiga ne postoji u biblioteci.");
                    break;
                case Konstante.GRESKA:
                    Console.WriteLine($"Greska: {odgovor[1]}");
                    break;
                default:
                    Console.WriteLine("Primljen je neispravan odgovor servera.");
                    break;
            }
        }

        static void PreuzmiListuKnjiga()
        {
            string zahtev = $"{Konstante.LISTA}{Konstante.SEPARATOR}{mojId}";
            byte[] primljeno = PosaljiUdpUpit(zahtev);

            // Server umesto liste moze poslati tekstualnu gresku (npr. nepoznat clan posle restarta servera)
            string greska;
            if (JeGreska(primljeno, out greska))
            {
                Console.WriteLine($"Greska: {greska}");
                return;
            }

            List<Knjiga> dostupne;
            using (MemoryStream ms = new MemoryStream(primljeno))
            {
                BinaryFormatter bf = new BinaryFormatter();
                dostupne = (List<Knjiga>)bf.Deserialize(ms);
            }

            if (dostupne.Count == 0)
            {
                Console.WriteLine("Trenutno nema dostupnih knjiga.");
                return;
            }

            Console.WriteLine("\n{0,-30} {1,-25} {2}", "Naslov", "Autor", "Iznajmljivana");
            Console.WriteLine(new string('-', 80));
            foreach (Knjiga k in dostupne)
            {
                string iznajmljivana = k.BrojIznajmljivanja > 0
                    ? $"da, u {k.BrojIznajmljivanja} uspesnih zahteva"
                    : "ne";
                Console.WriteLine("{0,-30} {1,-25} {2}", k.Naslov, k.Autor, iznajmljivana);
            }
        }

        #endregion
    }
}
