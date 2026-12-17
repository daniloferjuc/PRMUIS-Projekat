using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Serialization.Formatters.Binary;
using System.Text;
using System.Threading;
using CommonLibrary;

namespace Server
{
    internal class Server
    {
        static List<Knjiga> knjige = new List<Knjiga>();

        // Svaka prihvacena TCP uticnica i podaci o klijentu kome pripada (zadatak 6)
        static Dictionary<Socket, PodaciKlijenta> klijenti = new Dictionary<Socket, PodaciKlijenta>();

        // Pauza glavne petlje kada ni na jednoj uticnici nema dogadjaja (manja potrosnja procesora)
        const int PAUZA_MS = 10;

        // Svi do sada dodeljeni ID-jevi (da bi bili jedinstveni)
        static HashSet<int> dodeljeniId = new HashSet<int>();

        // Evidencija iznajmljenih knjiga (zadatak 4)
        static List<Iznajmljivanje> iznajmljivanja = new List<Iznajmljivanje>();

        static Random random = new Random();

        static void Main(string[] args)
        {
            Console.WriteLine("=== SERVER BIBLIOTEKE ===");

            // Zadatak 7: najpre se ucitavaju knjige, iznajmljivanja i clanovi.
            // Ako sacuvano stanje postoji, a nije ispravno, server se ne pokrece (da ga ne bi prepisao).
            if (!UcitajStanje())
            {
                Console.WriteLine("\nServer se ne pokrece. Pritisnite taster za izlaz.");
                Console.ReadKey(true);
                return;
            }

            #region Inicijalizacija uticnica

            // PRISTUPNA uticnica - TCP
            Socket tcpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPEndPoint tcpEP = new IPEndPoint(IPAddress.Any, Konstante.TCP_PORT);
            tcpSocket.Bind(tcpEP);
            tcpSocket.Listen(10);
            tcpSocket.Blocking = false;

            // INFO uticnica - UDP
            Socket udpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            IPEndPoint udpEP = new IPEndPoint(IPAddress.Any, Konstante.UDP_PORT);
            udpSocket.Bind(udpEP);
            udpSocket.Blocking = false;

            IPAddress lokalnaAdresa = PronadjiLokalnuIPv4Adresu();

            Console.WriteLine($"\nPRISTUPNA uticnica (TCP): {lokalnaAdresa}:{((IPEndPoint)tcpSocket.LocalEndPoint).Port}");
            Console.WriteLine($"INFO uticnica (UDP):      {lokalnaAdresa}:{((IPEndPoint)udpSocket.LocalEndPoint).Port}");
            Console.WriteLine("(server slusa na svim adresama racunara, lokalno se moze koristiti i 127.0.0.1)");

            #endregion

            // Zadatak 7: posle ucitavanja se proverava koje knjige nisu vracene na vreme
            IspisiZakasnele();
            IspisiMeni();

            #region Glavna petlja

            bool radi = true;
            while (radi)
            {
                // Zadatak 6, polling model (vezba 8): svaka uticnica je neblokirajuca i u svakom
                // prolazu se pita Poll(0) da li je spremna. Poll(0) se vraca odmah, pa nijedna
                // uticnica ne moze da zaustavi obradu ostalih.
                bool bilo = false;   // da li se u ovom prolazu nesto desilo

                // Zahtev za novu vezu na PRISTUPNOJ uticnici
                if (tcpSocket.Poll(0, SelectMode.SelectRead))
                {
                    PrihvatiKlijenta(tcpSocket);
                    bilo = true;
                }

                // UDP upit na INFO uticnici
                if (udpSocket.Poll(0, SelectMode.SelectRead))
                {
                    ObradiUdpUpit(udpSocket);
                    bilo = true;
                }

                // Uticnice svih povezanih klijenata
                foreach (Socket s in klijenti.Keys.ToList())
                {
                    if (!klijenti.ContainsKey(s))
                        continue;   // veza je zatvorena u ovom prolazu

                    if (ObradiUticnicuKlijenta(s))
                        bilo = true;
                }

                // Tastatura servera (taster po taster, bez cekanja)
                while (radi && Console.KeyAvailable)
                {
                    radi = ObradiTaster(Console.ReadKey(true));
                }

                if (bilo)
                {
                    KonzolniUnos.PonoviPitanje();   // ako je unos u toku, pitanje se prikazuje ponovo
                }
                else
                {
                    // Nista se nije desilo: kratka pauza da petlja ne bi trosila procesor
                    Thread.Sleep(PAUZA_MS);
                }
            }

            #endregion

            #region Zatvaranje

            // Stanje se ne cuva ovde: svaka izmena je sacuvana odmah kada je napravljena (zadatak 7)
            Console.WriteLine("Server zavrsava sa radom.");
            foreach (Socket s in klijenti.Keys)
            {
                s.Close();
            }
            tcpSocket.Close();
            udpSocket.Close();

            #endregion
        }

        #region Tastatura servera

        // Obradjuje jedan pritisnuti taster. Vraca false kada server treba da zavrsi rad.
        static bool ObradiTaster(ConsoleKeyInfo taster)
        {
            // Ako je u toku unos (npr. podaci o knjizi), taster pripada tom unosu
            if (KonzolniUnos.Aktivan)
            {
                if (KonzolniUnos.ObradiTaster(taster))
                    IspisiMeni();
                return true;
            }

            switch (char.ToUpper(taster.KeyChar))
            {
                case 'D':
                    ZapocniDodavanjeKnjige();
                    return true;          // meni se ispisuje tek kada se unos zavrsi
                case 'P':
                    ZapocniPokretanjeKlijenata();
                    return true;
                case 'L':
                    IspisiKnjige();
                    break;
                case 'K':
                    IspisiKlijente();
                    break;
                case 'I':
                    IspisiIznajmljivanja();
                    break;
                case 'X':
                    return false;
                default:
                    return true;
            }
            IspisiMeni();
            return true;
        }

        #endregion

        #region Prijava klijenta

        // Prihvata novu vezu. Uticnica se samo dodaje u evidenciju (jos bez ID-ja);
        // poruka PRIJAVA se obradjuje kada stigne, kao i svaka druga, pa server ne ceka na nju.
        static void PrihvatiKlijenta(Socket tcpSocket)
        {
            Socket klijentSocket;
            try
            {
                klijentSocket = tcpSocket.Accept();
            }
            catch (SocketException ex)
            {
                Console.WriteLine($"Greska pri prihvatanju veze: {ex.Message}");
                return;
            }

            klijentSocket.Blocking = false;
            string adresa = klijentSocket.RemoteEndPoint.ToString();
            klijenti.Add(klijentSocket, new PodaciKlijenta(adresa));

            Console.WriteLine($"\nNova konekcija sa adrese {adresa} (povezanih veza: {klijenti.Count})");
        }

        // Obradjuje jednu klijentsku uticnicu u prolazu petlje. Vraca true ako se nesto desilo.
        static bool ObradiUticnicuKlijenta(Socket s)
        {
            try
            {
                if (s.Poll(0, SelectMode.SelectError))
                {
                    OdjaviKlijenta(s);   // greska na vezi
                    return true;
                }

                // Ako klijentu nisu poslati svi odgovori, slanje se nastavlja kada uticnica moze da primi jos.
                // Dok ima neposlatih odgovora, od tog klijenta se ne citaju novi zahtevi - tako klijent koji
                // salje zahteve, a ne cita odgovore, zaustavlja samo sebe, a ne server i ostale klijente.
                if (TcpPoruke.ImaNeposlatih(s))
                {
                    if (s.Poll(0, SelectMode.SelectWrite))
                    {
                        TcpPoruke.NastaviSlanje(s);
                        if (klijenti[s].ZatvoriPosleSlanja && !TcpPoruke.ImaNeposlatih(s))
                            ZatvoriVezu(s);   // odbijena prijava: odgovor je sada poslat ceo
                        return true;
                    }
                    return false;
                }

                // Veza koja ceka zatvaranje ne obradjuje nove zahteve
                if (klijenti[s].ZatvoriPosleSlanja)
                {
                    ZatvoriVezu(s);
                    return true;
                }

                if (s.Poll(0, SelectMode.SelectRead))
                {
                    ObradiKlijenta(s);
                    return true;
                }
            }
            catch (SocketException)
            {
                OdjaviKlijenta(s);
                return true;
            }
            return false;
        }

        // Poziva se kada na uticnici klijenta ima podataka (ili je veza zatvorena)
        static void ObradiKlijenta(Socket klijentSocket)
        {
            List<string> poruke = TcpPoruke.PrimiDostupne(klijentSocket);
            if (poruke == null)
            {
                OdjaviKlijenta(klijentSocket);   // klijent je zatvorio vezu
                return;
            }

            // Moze da stigne i vise poruka odjednom, ili nijedna cela (tada se ceka ostatak)
            foreach (string poruka in poruke)
            {
                PodaciKlijenta klijent = klijenti[klijentSocket];

                if (!klijent.Prijavljen)
                {
                    if (!ObradiPrijavu(klijentSocket, klijent, poruka))
                        return;                  // prijava odbijena, veza je zatvorena
                }
                else
                {
                    klijent.BrojTcpZahteva++;
                    string odgovor = ObradiTcpPoruku(klijent.Id, poruka);
                    TcpPoruke.DodajZaSlanje(klijentSocket, odgovor);   // salje se odmah koliko moze, ostatak kasnije
                }
            }
        }

        // Prva poruka na novoj vezi mora biti PRIJAVA. Vraca false ako je prijava odbijena.
        static bool ObradiPrijavu(Socket klijentSocket, PodaciKlijenta klijent, string poruka)
        {
            // "PRIJAVA" = nov clan, "PRIJAVA|12345" = clan koji vec ima svoj broj
            string[] delovi = poruka.Split(Konstante.SEPARATOR);
            if (delovi[0] != Konstante.PRIJAVA || delovi.Length > 2)
            {
                Console.WriteLine($"\nOcekivana je prijava, a sa {klijent.Adresa} je stiglo: {poruka}");
                ZatvoriVezu(klijentSocket);
                return false;
            }

            int id;
            string greska = null;
            if (delovi.Length == 1)
            {
                // Nov clan: broj se dodeljuje tek kada je uspesno sacuvan
                id = GenerisiId();
                dodeljeniId.Add(id);
                if (!SacuvajStanje())
                {
                    dodeljeniId.Remove(id);
                    greska = "Server trenutno ne moze da sacuva podatke";
                }
            }
            else
            {
                if (!int.TryParse(delovi[1], out id) || !dodeljeniId.Contains(id))
                    greska = "Nepoznat clanski broj";
                else if (JePrijavljen(id))
                    greska = "Clan sa tim brojem je vec prijavljen";
            }

            if (greska != null)
            {
                string broj = delovi.Length == 2 ? delovi[1] : "(nov clan)";
                Console.WriteLine($"\nOdbijena prijava sa brojem {broj}: {greska}.");
                // Veza se zatvara tek kada klijent dobije ceo odgovor, da bi mogao da ponudi ponovni unos
                TcpPoruke.DodajZaSlanje(klijentSocket, $"{Konstante.GRESKA}{Konstante.SEPARATOR}{greska}");
                if (TcpPoruke.ImaNeposlatih(klijentSocket))
                    klijent.ZatvoriPosleSlanja = true;   // zatvara se u ObradiUticnicuKlijenta
                else
                    ZatvoriVezu(klijentSocket);          // odgovor je odmah poslat u celosti
                return false;
            }

            klijent.Id = id;
            TcpPoruke.DodajZaSlanje(klijentSocket, $"{Konstante.ID}{Konstante.SEPARATOR}{id}");

            Console.WriteLine($"\nKlijent {klijent.Adresa} je prijavljen i dobio je ID {id}. (prijavljenih: {klijenti.Values.Count(k => k.Prijavljen)})");
            return true;
        }

        // Da li je clan sa ovim brojem vec prijavljen preko neke druge veze?
        static bool JePrijavljen(int id)
        {
            foreach (var par in klijenti.ToList())
            {
                if (par.Value.Id != id)
                    continue;

                // Ako je clan upravo izasao i odmah se ponovo prijavljuje, moguce je da
                // prekid stare veze jos nije obradjen. Uticnica koja je "spremna za citanje",
                // a nema nijedan bajt, znaci da je druga strana zatvorila vezu.
                try
                {
                    if (par.Key.Poll(0, SelectMode.SelectRead) && par.Key.Available == 0)
                    {
                        OdjaviKlijenta(par.Key);
                        continue;
                    }
                }
                catch (SocketException)
                {
                    OdjaviKlijenta(par.Key);
                    continue;
                }

                return true;
            }
            return false;
        }

        static void OdjaviKlijenta(Socket klijentSocket)
        {
            PodaciKlijenta klijent;
            if (klijenti.TryGetValue(klijentSocket, out klijent))
            {
                if (klijent.Prijavljen)
                    Console.WriteLine($"\nClan {klijent.Id} je prekinuo vezu.");
                else
                    Console.WriteLine($"\nVeza sa {klijent.Adresa} je zatvorena pre prijave.");
            }
            ZatvoriVezu(klijentSocket);
        }

        // Uklanja uticnicu iz evidencije i zatvara je
        static void ZatvoriVezu(Socket klijentSocket)
        {
            klijenti.Remove(klijentSocket);
            TcpPoruke.Zaboravi(klijentSocket);
            klijentSocket.Close();
        }

        // Jedinstveni petocifreni broj (u evidenciju se dodaje tek posle uspesnog cuvanja)
        static int GenerisiId()
        {
            int id;
            do
            {
                id = random.Next(10000, 100000);
            } while (dodeljeniId.Contains(id));

            return id;
        }

        #endregion

        #region TCP zahtevi (zadaci 4 i 5)

        // Vraca odgovor koji se salje klijentu
        static string ObradiTcpPoruku(int idUticnice, string poruka)
        {
            string[] delovi = poruka.Split(Konstante.SEPARATOR);

            // Klijent u svakoj poruci salje svoj broj; mora se poklapati sa brojem dodeljenim ovoj vezi
            int id;
            if (delovi.Length < 2 || !int.TryParse(delovi[1], out id) || id != idUticnice)
            {
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Neispravan clanski broj";
            }

            if (delovi[0] == Konstante.IZNAJMI && delovi.Length == 5)
            {
                return IznajmiKnjigu(id, delovi[2], delovi[3], delovi[4]);
            }

            if (delovi[0] == Konstante.VRATI && delovi.Length == 4)
            {
                return VratiKnjigu(id, delovi[2], delovi[3]);
            }

            return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Nepoznat zahtev";
        }

        static string IznajmiKnjigu(int id, string naslov, string autor, string brojTekst)
        {
            int broj;
            if (!int.TryParse(brojTekst, out broj) || broj <= 0)
            {
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Broj primeraka mora biti pozitivan ceo broj";
            }

            Knjiga knjiga = PronadjiKnjigu(naslov, autor);
            if (knjiga == null)
            {
                Console.WriteLine($"\nClan {id}: iznajmljivanje odbijeno, knjiga \"{naslov}\" ne postoji.");
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Knjiga ne postoji u biblioteci";
            }

            if (knjiga.Kolicina < broj)
            {
                Console.WriteLine($"\nClan {id}: iznajmljivanje odbijeno, trazi {broj}, dostupno {knjiga.Kolicina} ({knjiga.Naslov}).");
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Nema dovoljno primeraka (dostupno: {knjiga.Kolicina})";
            }

            // Uspesno iznajmljivanje. Stanje pre izmene se pamti, da bi moglo da se vrati ako cuvanje ne uspe.
            KopijaStanja pre = NapraviKopiju();
            knjiga.Kolicina -= broj;
            knjiga.BrojIznajmljivanja++;   // broji se zahtev, ne broj primeraka

            DateTime datumVracanja = DateTime.Today.AddDays(Konstante.ROK_VRACANJA_DANA);
            string opis = Iznajmljivanje.OpisKnjige(knjiga.Naslov, knjiga.Autor);
            iznajmljivanja.Add(new Iznajmljivanje(opis, id, datumVracanja, broj));

            if (!SacuvajStanje())
            {
                VratiKopiju(pre);
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}{GRESKA_CUVANJA}";
            }

            Console.WriteLine($"\nClan {id} je iznajmio {broj} x \"{opis}\", rok za vracanje: {datumVracanja.ToString(Konstante.FORMAT_DATUMA)}");

            // Klijentu se vraca tacan zapis knjige i datum, da bi ih sacuvao kod sebe
            return $"{Konstante.OK}{Konstante.SEPARATOR}{opis}{Konstante.SEPARATOR}{datumVracanja:yyyy-MM-dd}";
        }

        // Zadatak 5: opis je "Naslov - Autor", isti onaj koji je server poslao pri iznajmljivanju
        static string VratiKnjigu(int id, string opis, string brojTekst)
        {
            int broj;
            if (!int.TryParse(brojTekst, out broj) || broj <= 0)
            {
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Broj primeraka mora biti pozitivan ceo broj";
            }

            Knjiga knjiga = knjige.FirstOrDefault(k =>
                Iznajmljivanje.OpisKnjige(k.Naslov, k.Autor).Equals(opis, StringComparison.OrdinalIgnoreCase));

            // Zapisi ovog clana za ovu knjigu, od najranijeg roka
            List<Iznajmljivanje> zapisi = iznajmljivanja
                .Where(i => i.Clan == id && i.Knjiga.Equals(opis, StringComparison.OrdinalIgnoreCase))
                .OrderBy(i => i.DatumVracanja)
                .ToList();
            int ukupnoKodClana = zapisi.Sum(i => i.BrojPrimeraka);

            if (knjiga == null || ukupnoKodClana < broj)
            {
                Console.WriteLine($"\nClan {id}: vracanje odbijeno, vraca {broj} x \"{opis}\", a kod sebe ima {ukupnoKodClana}.");
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}Nemate toliko iznajmljenih primeraka (kod vas: {ukupnoKodClana})";
            }

            KopijaStanja pre = NapraviKopiju();

            // Uvecava se kolicina na stanju
            knjiga.Kolicina += broj;

            // Iz evidencije se skida dati broj primeraka, prvo sa zapisa kojima rok najranije istice
            UmanjiZapise(zapisi, broj);
            iznajmljivanja.RemoveAll(i => i.BrojPrimeraka == 0);

            if (!SacuvajStanje())
            {
                VratiKopiju(pre);
                return $"{Konstante.GRESKA}{Konstante.SEPARATOR}{GRESKA_CUVANJA}";
            }

            Console.WriteLine($"\nClan {id} je vratio {broj} x \"{opis}\". Na stanju sada: {knjiga.Kolicina}.");
            return Konstante.OK;
        }

        // Skida 'broj' primeraka sa zapisa redom (zapisi su vec poredjani po roku)
        static void UmanjiZapise(List<Iznajmljivanje> zapisi, int broj)
        {
            foreach (Iznajmljivanje zapis in zapisi)
            {
                if (broj == 0) break;

                int skini = Math.Min(broj, zapis.BrojPrimeraka);
                zapis.BrojPrimeraka -= skini;
                broj -= skini;
            }
        }

        static void IspisiIznajmljivanja()
        {
            Console.WriteLine($"\nIznajmljivanja ({iznajmljivanja.Count}):");
            Console.WriteLine("{0,-7} {1,-34} {2,9} {3,12} {4,6}", "Clan", "Knjiga", "Primeraka", "Rok", "Kasni");
            Console.WriteLine(new string('-', 72));
            foreach (Iznajmljivanje i in iznajmljivanja)
            {
                int kasni = DanaKasnjenja(i);
                Console.WriteLine("{0,-7} {1,-34} {2,9} {3,12} {4,6}", i.Clan, i.Knjiga, i.BrojPrimeraka,
                    i.DatumVracanja.ToString(Konstante.FORMAT_DATUMA), kasni > 0 ? kasni + " d" : "-");
            }
        }

        #endregion

        #region Cuvanje stanja i zakasnele knjige (zadatak 7)

        const string GRESKA_CUVANJA = "Server trenutno ne moze da sacuva izmenu, pokusajte ponovo";

        // Vraca false ako sacuvano stanje postoji, a ne moze da se ucita (tada se server ne pokrece)
        static bool UcitajStanje()
        {
            if (!CuvanjeStanja.PostojiFajl())
            {
                if (CuvanjeStanja.PostojiRezervna())
                {
                    // Nema glavnog fajla, a postoji rezervna kopija: ovo nije prvo pokretanje
                    Console.WriteLine($"\nGRESKA: nedostaje fajl {CuvanjeStanja.PutanjaFajla},");
                    Console.WriteLine($"a postoji rezervna kopija {CuvanjeStanja.PutanjaRezervne}.");
                    Console.WriteLine("Proverite fajlove (npr. preimenujte .bak u biblioteka.txt) pa ponovo pokrenite server.");
                    return false;
                }

                // Prvo pokretanje: krece se od pocetnih knjiga, i to se odmah cuva
                DodajPocetneKnjige();
                if (!SacuvajStanje())
                {
                    Console.WriteLine("\nGRESKA: pocetno stanje ne moze da se sacuva, server ne moze da cuva podatke.");
                    return false;
                }
                Console.WriteLine($"\nPrvo pokretanje: ucitane su pocetne knjige. Stanje se cuva u {CuvanjeStanja.PutanjaFajla}");
                return true;
            }

            try
            {
                CuvanjeStanja.Ucitaj(knjige, iznajmljivanja, dodeljeniId);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                Console.WriteLine($"\nGRESKA: sacuvano stanje ne moze da se ucita iz {CuvanjeStanja.PutanjaFajla}");
                Console.WriteLine($"({ex.Message}).");
                Console.WriteLine("Fajl nije menjan. Ispravite ga ili vratite rezervnu kopiju (.bak), pa ponovo pokrenite server.");
                return false;
            }

            Console.WriteLine($"\nUcitano stanje iz {CuvanjeStanja.PutanjaFajla}");
            Console.WriteLine($"Knjiga: {knjige.Count}, iznajmljivanja: {iznajmljivanja.Count}, clanova: {dodeljeniId.Count}.");
            return true;
        }

        // Vraca false ako upis nije uspeo; tada pozivalac vraca stanje u memoriji na prethodno
        static bool SacuvajStanje()
        {
            try
            {
                CuvanjeStanja.Sacuvaj(knjige, iznajmljivanja, dodeljeniId);
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Console.WriteLine($"\nGRESKA: stanje nije sacuvano ({ex.Message}).");
                return false;
            }
        }

        // Kopija evidencija pre izmene, da bi se izmena ponistila ako cuvanje ne uspe
        class KopijaStanja
        {
            public List<Knjiga> Knjige;
            public List<Iznajmljivanje> Iznajmljivanja;
            public List<int> Clanovi;
        }

        static KopijaStanja NapraviKopiju()
        {
            return new KopijaStanja
            {
                Knjige = knjige.Select(k => new Knjiga(k.Naslov, k.Autor, k.Kolicina) { BrojIznajmljivanja = k.BrojIznajmljivanja }).ToList(),
                Iznajmljivanja = iznajmljivanja.Select(i => new Iznajmljivanje(i.Knjiga, i.Clan, i.DatumVracanja, i.BrojPrimeraka)).ToList(),
                Clanovi = dodeljeniId.ToList()
            };
        }

        static void VratiKopiju(KopijaStanja kopija)
        {
            knjige.Clear();
            knjige.AddRange(kopija.Knjige);
            iznajmljivanja.Clear();
            iznajmljivanja.AddRange(kopija.Iznajmljivanja);
            dodeljeniId.Clear();
            dodeljeniId.UnionWith(kopija.Clanovi);
        }

        // Broj dana koliko se kasni sa vracanjem (0 ako rok nije prosao)
        static int DanaKasnjenja(Iznajmljivanje i)
        {
            int dana = (DateTime.Today - i.DatumVracanja.Date).Days;
            return dana > 0 ? dana : 0;
        }

        // Ispis knjiga ciji je rok za vracanje prosao i koliko se kasni
        static void IspisiZakasnele()
        {
            List<Iznajmljivanje> zakasnele = iznajmljivanja
                .Where(i => DanaKasnjenja(i) > 0)
                .OrderByDescending(i => DanaKasnjenja(i))
                .ToList();

            if (zakasnele.Count == 0)
            {
                Console.WriteLine("Nema knjiga koje kasne sa vracanjem.");
                return;
            }

            Console.WriteLine($"\n*** KNJIGE KOJE NISU VRACENE NA VREME ({zakasnele.Count}) ***");
            Console.WriteLine("{0,-7} {1,-34} {2,9} {3,12} {4,8}", "Clan", "Knjiga", "Primeraka", "Rok", "Kasni");
            Console.WriteLine(new string('-', 74));
            foreach (Iznajmljivanje i in zakasnele)
            {
                int kasni = DanaKasnjenja(i);
                Console.WriteLine("{0,-7} {1,-34} {2,9} {3,12} {4,8}", i.Clan, i.Knjiga, i.BrojPrimeraka,
                    i.DatumVracanja.ToString(Konstante.FORMAT_DATUMA), kasni + (kasni % 10 == 1 && kasni % 100 != 11 ? " dan" : " dana"));
            }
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

                // Upit se belezi kod clana, ako je trenutno prijavljen
                PodaciKlijenta klijent = klijenti.Values.FirstOrDefault(k => k.Id == id);
                if (klijent != null)
                    klijent.BrojUdpUpita++;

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

        // Unos se zapocinje ovde, a knjiga se dodaje tek kada su sva polja popunjena (DodajKnjigu)
        static void ZapocniDodavanjeKnjige()
        {
            Console.WriteLine("\n--- Dodavanje knjige ---");
            KonzolniUnos.Zapocni(
                new List<string> { "Naslov: ", "Autor: ", "Kolicina: " },
                new List<KonzolniUnos.Provera> { ProveriTekst, ProveriTekst, ProveriKolicinu },
                odgovori => DodajKnjigu(odgovori[0], odgovori[1], int.Parse(odgovori[2])));
        }

        static string ProveriTekst(string tekst)
        {
            if (tekst == "")
                return "Polje ne sme biti prazno.";
            if (tekst.Contains(Konstante.SEPARATOR))
                return $"Polje ne sme sadrzati znak '{Konstante.SEPARATOR}'.";
            return null;
        }

        static string ProveriKolicinu(string tekst)
        {
            int kolicina;
            if (!int.TryParse(tekst, out kolicina) || kolicina < 0)
                return "Neispravan unos, unesite ceo broj >= 0.";
            return null;
        }

        static void DodajKnjigu(string naslov, string autor, int kolicina)
        {
            KopijaStanja pre = NapraviKopiju();

            // Ako knjiga vec postoji, samo se uvecava kolicina
            Knjiga postojeca = PronadjiKnjigu(naslov, autor);
            if (postojeca != null)
                postojeca.Kolicina += kolicina;
            else
                knjige.Add(new Knjiga(naslov, autor, kolicina));

            if (!SacuvajStanje())
            {
                VratiKopiju(pre);
                Console.WriteLine("Knjiga NIJE dodata, jer izmena nije mogla da se sacuva.");
                return;
            }

            if (postojeca != null)
                Console.WriteLine($"Knjiga vec postoji, nova kolicina je {postojeca.Kolicina}.");
            else
                Console.WriteLine("Knjiga je dodata.");
        }

        static Knjiga PronadjiKnjigu(string naslov, string autor)
        {
            return knjige.FirstOrDefault(k =>
                k.Naslov.Equals(naslov, StringComparison.OrdinalIgnoreCase) &&
                k.Autor.Equals(autor, StringComparison.OrdinalIgnoreCase));
        }

        static void IspisiKnjige()
        {
            Console.WriteLine("\n{0,-26} {1,-20} {2,8} {3,15}", "Naslov", "Autor", "Kolicina", "Iznajmljivanja");
            Console.WriteLine(new string('-', 72));
            foreach (Knjiga k in knjige)
            {
                Console.WriteLine("{0,-26} {1,-20} {2,8} {3,15}", k.Naslov, k.Autor, k.Kolicina, k.BrojIznajmljivanja);
            }
        }

        #endregion

        #region Pomocne metode

        static void IspisiKlijente()
        {
            Console.WriteLine($"\nPovezani klijenti ({klijenti.Count}):");
            Console.WriteLine("{0,-7} {1,-22} {2,-10} {3,4} {4,4}", "Clan", "Adresa", "Povezan", "TCP", "UDP");
            Console.WriteLine(new string('-', 51));
            foreach (PodaciKlijenta k in klijenti.Values)
            {
                string clan = k.Prijavljen ? k.Id.ToString() : "-";
                Console.WriteLine("{0,-7} {1,-22} {2,-10} {3,4} {4,4}", clan, k.Adresa, k.VremePovezivanja.ToString("HH:mm:ss"), k.BrojTcpZahteva, k.BrojUdpUpita);
            }
        }

        static void IspisiMeni()
        {
            Console.WriteLine("\n[D] dodaj knjigu  [L] knjige  [K] klijenti  [I] iznajmljivanja  [P] pokreni klijente  [X] kraj");
        }

        // Kao na vezbi 9: programsko pokretanje vise klijenata (klasa Process).
        // Klijent.exe se trazi u izlaznom folderu projekta Klijent (ista konfiguracija, npr. Debug).
        static void ZapocniPokretanjeKlijenata()
        {
            Console.WriteLine("\n--- Pokretanje klijenata ---");
            KonzolniUnos.Zapocni(
                new List<string> { "Koliko klijenata da se pokrene (1-10)? " },
                new List<KonzolniUnos.Provera> { ProveriBrojKlijenata },
                odgovori => PokreniKlijente(int.Parse(odgovori[0])));
        }

        static string ProveriBrojKlijenata(string tekst)
        {
            int broj;
            if (!int.TryParse(tekst, out broj) || broj < 1 || broj > 10)
                return "Unesite broj od 1 do 10.";
            return null;
        }

        static void PokreniKlijente(int broj)
        {
            // ...\Server\bin\Debug\ -> ...\Klijent\bin\Debug\Klijent.exe
            string izlazni = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            DirectoryInfo izlazniFolder = new DirectoryInfo(izlazni);              // ...\Server\bin\Debug
            DirectoryInfo folderResenja = izlazniFolder.Parent?.Parent?.Parent;    // folder sa .sln fajlom
            string putanja = folderResenja == null ? null :
                Path.Combine(folderResenja.FullName, "Klijent", "bin", izlazniFolder.Name, "Klijent.exe");

            if (putanja == null || !File.Exists(putanja))
            {
                Console.WriteLine($"Nije pronadjen Klijent.exe ({putanja}). Prvo build-ujte ceo solution.");
                return;
            }

            try
            {
                for (int i = 0; i < broj; i++)
                {
                    Process klijentProces = new Process();
                    klijentProces.StartInfo.FileName = putanja;
                    klijentProces.StartInfo.UseShellExecute = true;   // svaki klijent u svom prozoru
                    klijentProces.Start();
                    Console.WriteLine($"Pokrenut klijent #{i + 1}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Klijent nije pokrenut: {ex.Message}");
            }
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
