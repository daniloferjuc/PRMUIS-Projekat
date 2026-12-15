using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Formatters.Binary;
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

                // Da li je stigao UDP upit? (ne ceka se)
                if (udpSocket.Poll(0, SelectMode.SelectRead))
                {
                    ObradiUdpUpit(udpSocket);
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

        #region UDP upiti (zadatak 3)

        static void ObradiUdpUpit(Socket udpSocket)
        {
            byte[] buffer = new byte[Konstante.VELICINA_BAFERA];
            EndPoint posiljaocEP = new IPEndPoint(IPAddress.Any, 0);

            try
            {
                int brBajta = udpSocket.ReceiveFrom(buffer, ref posiljaocEP);
                string poruka = Encoding.UTF8.GetString(buffer, 0, brBajta);
                string[] delovi = poruka.Split(Konstante.SEPARATOR);

                // Svaki upit pocinje komandom i ID-jem clana
                int id;
                if (delovi.Length < 2 || !int.TryParse(delovi[1], out id) || !dodeljeniId.Contains(id))
                {
                    Console.WriteLine($"\nUDP upit od nepoznatog clana ({posiljaocEP}): {poruka}");
                    PosaljiUdp(udpSocket, $"{Konstante.GRESKA}{Konstante.SEPARATOR}Nepoznat clan", posiljaocEP);
                    return;
                }

                if (delovi[0] == Konstante.PROVERA && delovi.Length == 4)
                {
                    ProveriKnjigu(udpSocket, posiljaocEP, id, delovi[2], delovi[3]);
                }
                else if (delovi[0] == Konstante.LISTA)
                {
                    PosaljiListuKnjiga(udpSocket, posiljaocEP, id);
                }
                else
                {
                    PosaljiUdp(udpSocket, $"{Konstante.GRESKA}{Konstante.SEPARATOR}Nepoznat zahtev", posiljaocEP);
                }
            }
            catch (SocketException ex)
            {
                // Na Windowsu, ako je klijent zatvorio svoju UDP uticnicu pre nego sto je stigao
                // odgovor, sledeci ReceiveFrom javi ConnectionReset. To nije prava greska, pa se preskace.
                if (ex.SocketErrorCode != SocketError.ConnectionReset)
                {
                    Console.WriteLine($"Greska pri obradi UDP upita: {ex.Message}");
                }
            }
        }

        static void ProveriKnjigu(Socket udpSocket, EndPoint posiljaocEP, int id, string naslov, string autor)
        {
            Knjiga knjiga = PronadjiKnjigu(naslov, autor);
            string odgovor;

            if (knjiga == null)
            {
                odgovor = Konstante.NE_POSTOJI;
            }
            else if (knjiga.Kolicina > 0)
            {
                odgovor = $"{Konstante.DOSTUPNA}{Konstante.SEPARATOR}{knjiga.Kolicina}";
            }
            else
            {
                odgovor = Konstante.NEDOSTUPNA;
            }

            Console.WriteLine($"\nClan {id} proverava knjigu \"{naslov}\" ({autor}) -> {odgovor}");
            PosaljiUdp(udpSocket, odgovor, posiljaocEP);
        }

        // Salje se lista objekata Knjiga (samo one sa kolicinom > 0), serijalizovana kao na vezbi 7
        static void PosaljiListuKnjiga(Socket udpSocket, EndPoint posiljaocEP, int id)
        {
            List<Knjiga> dostupne = knjige.Where(k => k.Kolicina > 0).ToList();

            byte[] podaci;
            using (MemoryStream ms = new MemoryStream())
            {
                BinaryFormatter bf = new BinaryFormatter();
                bf.Serialize(ms, dostupne);
                podaci = ms.ToArray();
            }

            udpSocket.SendTo(podaci, posiljaocEP);
            Console.WriteLine($"\nClan {id} je zatrazio listu knjiga, poslato {dostupne.Count} knjiga ({podaci.Length} bajta).");
        }

        static void PosaljiUdp(Socket udpSocket, string poruka, EndPoint primalacEP)
        {
            udpSocket.SendTo(Encoding.UTF8.GetBytes(poruka), primalacEP);
        }

        #endregion

        #region Knjige

        static void DodajPocetneKnjige()
        {
            knjige.Add(new Knjiga("Na Drini cuprija", "Ivo Andric", 3));
            knjige.Add(new Knjiga("Prokleta avlija", "Ivo Andric", 2));
            knjige.Add(new Knjiga("Dervis i smrt", "Mesa Selimovic", 1));
            knjige.Add(new Knjiga("Seobe", "Milos Crnjanski", 0));   // za proveru knjige bez primeraka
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
            if (naslov.Contains(Konstante.SEPARATOR) || autor.Contains(Konstante.SEPARATOR))
            {
                Console.WriteLine($"Naslov i autor ne smeju sadrzati znak '{Konstante.SEPARATOR}'. Knjiga nije dodata.");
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
            Console.WriteLine("\n{0,-30} {1,-25} {2,8} {3,14}", "Naslov", "Autor", "Kolicina", "Iznajmljivanja");
            Console.WriteLine(new string('-', 80));
            foreach (Knjiga k in knjige)
            {
                Console.WriteLine("{0,-30} {1,-25} {2,8} {3,14}", k.Naslov, k.Autor, k.Kolicina, k.BrojIznajmljivanja);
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
