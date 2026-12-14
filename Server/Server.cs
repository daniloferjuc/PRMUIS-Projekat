using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CommonLibrary;

namespace Server
{
    internal class Server
    {
        static List<Knjiga> knjige = new List<Knjiga>();

        // Svaka prihvacena TCP uticnica i ID klijenta kome pripada
        static Dictionary<Socket, int> klijenti = new Dictionary<Socket, int>();

        // Svi do sada dodeljeni ID-jevi (da bi bili jedinstveni)
        static HashSet<int> dodeljeniId = new HashSet<int>();

        static Random random = new Random();

        static void Main(string[] args)
        {
            #region Inicijalizacija uticnica

            // PRISTUPNA uticnica - TCP
            Socket tcpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPEndPoint tcpEP = new IPEndPoint(IPAddress.Any, Konstante.TCP_PORT);
            tcpSocket.Bind(tcpEP);
            tcpSocket.Listen(10);

            // INFO uticnica - UDP
            Socket udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            IPEndPoint udpEP = new IPEndPoint(IPAddress.Any, Konstante.UDP_PORT);
            udpSocket.Bind(udpEP);

            IPAddress lokalnaAdresa = PronadjiLokalnuIPv4Adresu();

            Console.WriteLine("=== SERVER BIBLIOTEKE ===");
            Console.WriteLine($"PRISTUPNA uticnica (TCP): {lokalnaAdresa}:{((IPEndPoint)tcpSocket.LocalEndPoint).Port}");
            Console.WriteLine($"INFO uticnica (UDP):      {lokalnaAdresa}:{((IPEndPoint)udpSocket.LocalEndPoint).Port}");
            Console.WriteLine("(server slusa na svim adresama racunara, lokalno se moze koristiti i 127.0.0.1)");

            #endregion

            DodajPocetneKnjige();
            IspisiMeni();

            #region Glavna petlja

            bool radi = true;
            while (radi)
            {
                // Da li neki klijent ceka da bude prihvacen? (ceka se najvise 100 ms)
                if (tcpSocket.Poll(100 * 1000, SelectMode.SelectRead))
                {
                    PrihvatiKlijenta(tcpSocket);
                }

                // Da li je pritisnut taster u konzoli servera?
                if (Console.KeyAvailable)
                {
                    ConsoleKeyInfo taster = Console.ReadKey(true);
                    switch (char.ToUpper(taster.KeyChar))
                    {
                        case 'D':
                            DodajKnjigu();
                            break;
                        case 'L':
                            IspisiKnjige();
                            break;
                        case 'K':
                            IspisiKlijente();
                            break;
                        case 'X':
                            radi = false;
                            break;
                    }
                    if (radi) IspisiMeni();
                }
            }

            #endregion

            #region Zatvaranje

            Console.WriteLine("Server zavrsava sa radom.");
            foreach (Socket s in klijenti.Keys)
            {
                s.Close();
            }
            tcpSocket.Close();
            udpSocket.Close();

            #endregion
        }

        #region Prijava klijenta

        static void PrihvatiKlijenta(Socket tcpSocket)
        {
            Socket klijentSocket = tcpSocket.Accept();
            IPEndPoint klijentEP = klijentSocket.RemoteEndPoint as IPEndPoint;
            Console.WriteLine($"\nNova konekcija sa adrese {klijentEP}");

            try
            {
                // Klijent odmah posle povezivanja salje poruku PRIJAVA
                string poruka = TcpPoruke.Primi(klijentSocket);
                if (poruka == null)
                {
                    klijentSocket.Close();
                    return;
                }

                if (poruka != Konstante.PRIJAVA)
                {
                    Console.WriteLine($"Ocekivana je prijava, a stiglo je: {poruka}");
                    TcpPoruke.Zaboravi(klijentSocket);
                    klijentSocket.Close();
                    return;
                }

                int id = GenerisiId();
                klijenti.Add(klijentSocket, id);

                string odgovor = $"{Konstante.ID}{Konstante.SEPARATOR}{id}";
                TcpPoruke.Posalji(klijentSocket, odgovor);

                Console.WriteLine($"Klijent {klijentEP} je prijavljen i dobio je ID {id}.");
            }
            catch (SocketException ex)
            {
                Console.WriteLine($"Greska prilikom prijave klijenta: {ex.Message}");
                // Ako je klijent vec bio dodat u evidenciju, uklanja se
                klijenti.Remove(klijentSocket);
                TcpPoruke.Zaboravi(klijentSocket);
                klijentSocket.Close();
            }
        }

        // Jedinstveni petocifreni broj
        static int GenerisiId()
        {
            int id;
            do
            {
                id = random.Next(10000, 100000);
            } while (dodeljeniId.Contains(id));

            dodeljeniId.Add(id);
            return id;
        }

        #endregion

        #region Knjige

        static void DodajPocetneKnjige()
        {
            knjige.Add(new Knjiga("Na Drini cuprija", "Ivo Andric", 3));
            knjige.Add(new Knjiga("Prokleta avlija", "Ivo Andric", 2));
            knjige.Add(new Knjiga("Dervis i smrt", "Mesa Selimovic", 1));
        }

        static void DodajKnjigu()
        {
            Console.WriteLine("\n--- Dodavanje knjige ---");
            Console.Write("Naslov: ");
            string naslov = Console.ReadLine().Trim();
            Console.Write("Autor: ");
            string autor = Console.ReadLine().Trim();

            int kolicina;
            Console.Write("Kolicina: ");
            while (!int.TryParse(Console.ReadLine(), out kolicina) || kolicina < 0)
            {
                Console.Write("Neispravan unos, unesite ceo broj >= 0: ");
            }

            if (naslov == "" || autor == "")
            {
                Console.WriteLine("Naslov i autor ne smeju biti prazni. Knjiga nije dodata.");
                return;
            }

            // Ako knjiga vec postoji, samo se uvecava kolicina
            Knjiga postojeca = PronadjiKnjigu(naslov, autor);
            if (postojeca != null)
            {
                postojeca.Kolicina += kolicina;
                Console.WriteLine($"Knjiga vec postoji, nova kolicina je {postojeca.Kolicina}.");
            }
            else
            {
                knjige.Add(new Knjiga(naslov, autor, kolicina));
                Console.WriteLine("Knjiga je dodata.");
            }
        }

        static Knjiga PronadjiKnjigu(string naslov, string autor)
        {
            return knjige.FirstOrDefault(k =>
                k.Naslov.Equals(naslov, StringComparison.OrdinalIgnoreCase) &&
                k.Autor.Equals(autor, StringComparison.OrdinalIgnoreCase));
        }

        static void IspisiKnjige()
        {
            Console.WriteLine("\n{0,-30} {1,-25} {2,8}", "Naslov", "Autor", "Kolicina");
            Console.WriteLine(new string('-', 65));
            foreach (Knjiga k in knjige)
            {
                Console.WriteLine("{0,-30} {1,-25} {2,8}", k.Naslov, k.Autor, k.Kolicina);
            }
        }

        #endregion

        #region Pomocne metode

        static void IspisiKlijente()
        {
            Console.WriteLine($"\nPrijavljeni klijenti ({klijenti.Count}):");
            foreach (var par in klijenti)
            {
                Console.WriteLine($"  ID {par.Value} - {par.Key.RemoteEndPoint}");
            }
        }

        static void IspisiMeni()
        {
            Console.WriteLine("\n[D] dodaj knjigu   [L] lista knjiga   [K] prijavljeni klijenti   [X] kraj");
        }

        // Kao na vezbi 6: prva IPv4 adresa racunara
        static IPAddress PronadjiLokalnuIPv4Adresu()
        {
            IPAddress[] adrese = Dns.GetHostAddresses(Dns.GetHostName());
            foreach (IPAddress adresa in adrese)
            {
                if (adresa.AddressFamily == AddressFamily.InterNetwork)
                {
                    return adresa;
                }
            }
            return IPAddress.Loopback;
        }

        #endregion
    }
}
