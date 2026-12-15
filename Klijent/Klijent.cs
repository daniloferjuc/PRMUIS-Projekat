using System;
using System.Collections.Generic;
using System.Globalization;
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

        // PRISTUPNA (TCP) uticnica
        static Socket tcpSocket;

        // Iznajmljene knjige ovog clana; cuvaju se i u fajlu (zadatak 4)
        static List<Iznajmljivanje> mojeKnjige = new List<Iznajmljivanje>();

        // Ako postojeci fajl nije mogao da se procita, ne sme se prepisati nepotpunom listom
        static bool fajlNijeUcitan = false;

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
            int stariId = UnesiClanskiBroj();

            tcpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPEndPoint serverEP = new IPEndPoint(serverIP, Konstante.TCP_PORT);

            try
            {
                tcpSocket.Connect(serverEP);
                Console.WriteLine($"Povezan sa serverom {serverEP}.");

                // Nov clan salje "PRIJAVA", postojeci "PRIJAVA|12345"
                string prijava = stariId == 0
                    ? Konstante.PRIJAVA
                    : $"{Konstante.PRIJAVA}{Konstante.SEPARATOR}{stariId}";
                TcpPoruke.Posalji(tcpSocket, prijava);

                string odgovor = TcpPoruke.Primi(tcpSocket);
                if (odgovor == null)
                {
                    Console.WriteLine("Server je zatvorio vezu.");
                    tcpSocket.Close();
                    return;
                }

                // Odgovor je oblika "ID|12345" ili "GRESKA|opis"
                string[] delovi = odgovor.Split(Konstante.SEPARATOR);
                if (delovi[0] == Konstante.GRESKA && delovi.Length == 2)
                {
                    Console.WriteLine($"Prijava odbijena: {delovi[1]}.");
                    tcpSocket.Close();
                    Console.ReadKey();
                    return;
                }
                if (delovi.Length != 2 || delovi[0] != Konstante.ID)
                {
                    Console.WriteLine($"Neocekivan odgovor servera: {odgovor}");
                    tcpSocket.Close();
                    return;
                }

                mojId = int.Parse(delovi[1]);
                Console.WriteLine($"Uspesna prijava. Vas identifikacioni broj je {mojId}.");

                UcitajMojeKnjige();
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
                Console.WriteLine("\n[1] proveri knjigu   [2] lista dostupnih knjiga   [3] iznajmi   [4] moje knjige   [0] izlaz");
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
                        case "3":
                            IznajmiKnjigu();
                            break;
                        case "4":
                            IspisiMojeKnjige();
                            break;
                        default:
                            Console.WriteLine("Nepostojeca opcija.");
                            break;
                    }
                }
                catch (VezaPrekinutaException)
                {
                    Console.WriteLine("Veza sa serverom je prekinuta. Vase iznajmljene knjige su sacuvane u fajlu.");
                    break;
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

            // Ponovni pokusaj upisa, za slucaj da neki raniji upis nije uspeo
            if (mojeKnjige.Count > 0)
            {
                SacuvajMojeKnjige();
            }

            Console.WriteLine("Klijent zavrsava sa radom.");
            try
            {
                tcpSocket.Shutdown(SocketShutdown.Both);
            }
            catch (SocketException) { }   // veza je mozda vec prekinuta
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

            Console.WriteLine("\n{0,-26} {1,-20} {2}", "Naslov", "Autor", "Iznajmljivana");
            Console.WriteLine(new string('-', 72));
            foreach (Knjiga k in dostupne)
            {
                string iznajmljivana = k.BrojIznajmljivanja > 0
                    ? $"da (uspesnih zahteva: {k.BrojIznajmljivanja})"
                    : "ne";
                Console.WriteLine("{0,-26} {1,-20} {2}", k.Naslov, k.Autor, iznajmljivana);
            }
        }

        #endregion

        // Postojeci clan unosi svoj broj, da bi nastavio sa svojim iznajmljenim knjigama
        static int UnesiClanskiBroj()
        {
            while (true)
            {
                Console.Write("Vas clanski broj (Enter ako ste nov clan): ");
                string unos = (Console.ReadLine() ?? "").Trim();
                if (unos == "")
                {
                    return 0;
                }

                int id;
                if (int.TryParse(unos, out id) && id > 0)
                {
                    return id;
                }

                Console.WriteLine("Clanski broj mora biti pozitivan ceo broj.");
            }
        }

        #region Iznajmljivanje (zadatak 4)

        // Kada server zatvori vezu, TcpPoruke.Primi vraca null
        class VezaPrekinutaException : Exception { }

        static string PosaljiTcpZahtev(string zahtev)
        {
            TcpPoruke.Posalji(tcpSocket, zahtev);
            string odgovor = TcpPoruke.Primi(tcpSocket);
            if (odgovor == null)
            {
                throw new VezaPrekinutaException();
            }
            return odgovor;
        }

        static void IznajmiKnjigu()
        {
            Console.Write("Naslov: ");
            string naslov = (Console.ReadLine() ?? "").Trim();
            Console.Write("Autor: ");
            string autor = (Console.ReadLine() ?? "").Trim();

            int broj;
            Console.Write("Broj primeraka: ");
            while (!int.TryParse(Console.ReadLine(), out broj) || broj <= 0)
            {
                Console.Write("Unesite pozitivan ceo broj: ");
            }

            char s = Konstante.SEPARATOR;
            string odgovor = PosaljiTcpZahtev($"{Konstante.IZNAJMI}{s}{mojId}{s}{naslov}{s}{autor}{s}{broj}");

            // Uspeh: "OK|Naslov - Autor|2026-12-29", greska: "GRESKA|opis"
            string[] delovi = odgovor.Split(Konstante.SEPARATOR);
            if (delovi[0] == Konstante.OK && delovi.Length == 3)
            {
                DateTime datumVracanja = DateTime.ParseExact(delovi[2], "yyyy-MM-dd", CultureInfo.InvariantCulture);
                mojeKnjige.Add(new Iznajmljivanje(delovi[1], mojId, datumVracanja, broj));
                SacuvajMojeKnjige();

                Console.WriteLine($"Uspesno ste iznajmili {broj} x \"{delovi[1]}\". Rok za vracanje: {datumVracanja.ToString(Konstante.FORMAT_DATUMA)}");
            }
            else if (delovi[0] == Konstante.GRESKA && delovi.Length == 2)
            {
                Console.WriteLine($"Iznajmljivanje nije uspelo: {delovi[1]}.");
            }
            else
            {
                Console.WriteLine("Primljen je neispravan odgovor servera.");
            }
        }

        static void IspisiMojeKnjige()
        {
            if (mojeKnjige.Count == 0)
            {
                Console.WriteLine("Nemate iznajmljenih knjiga.");
                return;
            }

            Console.WriteLine("\n{0,-40} {1,9} {2,12}", "Knjiga", "Primeraka", "Rok");
            Console.WriteLine(new string('-', 63));
            foreach (Iznajmljivanje i in mojeKnjige)
            {
                Console.WriteLine("{0,-40} {1,9} {2,12}", i.Knjiga, i.BrojPrimeraka, i.DatumVracanja.ToString(Konstante.FORMAT_DATUMA));
            }
        }

        // Fajl se nalazi u folderu u kom je Klijent.exe (bez obzira odakle je program pokrenut),
        // posebno za svakog clana
        static string PutanjaFajla()
        {
            return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, $"iznajmljene_{mojId}.txt");
        }

        // Svaki red fajla: Knjiga|BrojPrimeraka|DatumVracanja
        // Vraca false ako upis nije uspeo; podaci tada ostaju u memoriji i upis se ponavlja
        // pri sledecoj promeni i pri izlasku iz programa.
        static bool SacuvajMojeKnjige()
        {
            if (fajlNijeUcitan)
            {
                Console.WriteLine("UPOZORENJE: postojeci fajl nije ucitan, pa se ne prepisuje. Zaduzenja su sacuvana samo u memoriji.");
                return false;
            }

            List<string> redovi = new List<string>();
            foreach (Iznajmljivanje i in mojeKnjige)
            {
                redovi.Add($"{i.Knjiga}{Konstante.SEPARATOR}{i.BrojPrimeraka}{Konstante.SEPARATOR}{i.DatumVracanja:yyyy-MM-dd}");
            }

            try
            {
                File.WriteAllLines(PutanjaFajla(), redovi);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.WriteLine($"UPOZORENJE: cuvanje u fajl nije uspelo ({ex.Message}).");
                Console.WriteLine("Zaduzenja su zapamcena u memoriji; upis ce se ponoviti pri sledecoj promeni i pri izlasku.");
                return false;
            }
        }

        static void UcitajMojeKnjige()
        {
            mojeKnjige.Clear();
            fajlNijeUcitan = false;
            if (!File.Exists(PutanjaFajla()))
            {
                return;
            }

            string[] redoviFajla;
            try
            {
                redoviFajla = File.ReadAllLines(PutanjaFajla());
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                fajlNijeUcitan = true;
                Console.WriteLine($"UPOZORENJE: fajl sa iznajmljenim knjigama nije moguce procitati ({ex.Message}).");
                return;
            }

            foreach (string red in redoviFajla)
            {
                string[] delovi = red.Split(Konstante.SEPARATOR);
                int broj;
                DateTime datum;
                if (delovi.Length == 3 && int.TryParse(delovi[1], out broj) &&
                    DateTime.TryParseExact(delovi[2], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out datum))
                {
                    mojeKnjige.Add(new Iznajmljivanje(delovi[0], mojId, datum, broj));
                }
            }

            Console.WriteLine($"Ucitano iznajmljenih knjiga iz fajla: {mojeKnjige.Count}.");
        }

        #endregion
    }
}
