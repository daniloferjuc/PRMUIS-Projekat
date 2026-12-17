using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CommonLibrary;

namespace Server
{
    // Zadatak 7: celo stanje servera (knjige, iznajmljivanja, clanovi) cuva se u JEDAN
    // tekstualni fajl pored Server.exe, pa su sve tri evidencije uvek medjusobno uskladjene.
    //
    //   [KNJIGE]
    //   Naslov|Autor|Kolicina|BrojIznajmljivanja
    //   [IZNAJMLJIVANJA]
    //   Knjiga|Clan|yyyy-MM-dd|BrojPrimeraka
    //   [CLANOVI]
    //   12345
    //   [KRAJ]
    //
    // [KRAJ] na kraju pokazuje da je fajl upisan do kraja.
    internal static class CuvanjeStanja
    {
        const string IME_FAJLA = "biblioteka.txt";
        const string FORMAT_DATUMA_FAJL = "yyyy-MM-dd";

        const string KNJIGE = "[KNJIGE]";
        const string IZNAJMLJIVANJA = "[IZNAJMLJIVANJA]";
        const string CLANOVI = "[CLANOVI]";
        const string KRAJ = "[KRAJ]";

        public static string PutanjaFajla
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, IME_FAJLA); }
        }

        // Privremeni fajl (upis u toku) i rezervna kopija prethodnog stanja
        static string PutanjaPrivremenog { get { return PutanjaFajla + ".tmp"; } }
        public static string PutanjaRezervne { get { return PutanjaFajla + ".bak"; } }

        public static bool PostojiFajl()
        {
            return File.Exists(PutanjaFajla);
        }

        // Ako glavni fajl ne postoji, a postoji rezervna kopija, stanje je nepotpuno (ne radi se o prvom pokretanju)
        public static bool PostojiRezervna()
        {
            return File.Exists(PutanjaRezervne);
        }

        #region Cuvanje

        // Baca IOException ili UnauthorizedAccessException ako upis ne uspe.
        // Tada glavni fajl ostaje onakav kakav je bio pre poziva.
        public static void Sacuvaj(List<Knjiga> knjige, List<Iznajmljivanje> iznajmljivanja, HashSet<int> clanovi)
        {
            List<string> linije = new List<string>();

            linije.Add(KNJIGE);
            foreach (Knjiga k in knjige)
            {
                linije.Add($"{k.Naslov}|{k.Autor}|{k.Kolicina}|{k.BrojIznajmljivanja}");
            }

            linije.Add(IZNAJMLJIVANJA);
            foreach (Iznajmljivanje i in iznajmljivanja)
            {
                linije.Add($"{i.Knjiga}|{i.Clan}|{i.DatumVracanja.ToString(FORMAT_DATUMA_FAJL, CultureInfo.InvariantCulture)}|{i.BrojPrimeraka}");
            }

            linije.Add(CLANOVI);
            foreach (int id in clanovi)
            {
                linije.Add(id.ToString());
            }

            linije.Add(KRAJ);

            // Prvo se ceo novi sadrzaj upise u privremeni fajl
            File.WriteAllLines(PutanjaPrivremenog, linije);

            // Zatim privremeni fajl zameni glavni. File.Replace to radi u jednom koraku,
            // a prethodni glavni fajl sacuva kao rezervnu kopiju (.bak).
            if (File.Exists(PutanjaFajla))
                File.Replace(PutanjaPrivremenog, PutanjaFajla, PutanjaRezervne);
            else
                File.Move(PutanjaPrivremenog, PutanjaFajla);   // prvi upis
        }

        #endregion

        #region Ucitavanje

        // Ucitava sve tri evidencije iz fajla. Ako fajl ne moze da se procita ili nije ispravan,
        // baca izuzetak (IOException, UnauthorizedAccessException ili FormatException)
        // i ne menja prosledjene liste.
        public static void Ucitaj(List<Knjiga> knjige, List<Iznajmljivanje> iznajmljivanja, HashSet<int> clanovi)
        {
            string[] linije = File.ReadAllLines(PutanjaFajla);

            List<Knjiga> noveKnjige = new List<Knjiga>();
            List<Iznajmljivanje> novaIznajmljivanja = new List<Iznajmljivanje>();
            HashSet<int> noviClanovi = new HashSet<int>();

            string sekcija = null;
            bool imaKraj = false;
            HashSet<string> pronadjeneSekcije = new HashSet<string>();

            for (int r = 0; r < linije.Length; r++)
            {
                string linija = linije[r].Trim();
                if (linija == "")
                    continue;

                if (imaKraj)
                    throw new FormatException($"red {r + 1}: tekst posle oznake {KRAJ}");

                if (linija == KNJIGE || linija == IZNAJMLJIVANJA || linija == CLANOVI)
                {
                    sekcija = linija;
                    pronadjeneSekcije.Add(linija);
                    continue;
                }
                if (linija == KRAJ)
                {
                    imaKraj = true;
                    continue;
                }

                string[] d = linija.Split(Konstante.SEPARATOR);

                if (sekcija == KNJIGE)
                {
                    int kolicina, broj;
                    if (d.Length != 4 || d[0] == "" || d[1] == "" ||
                        !int.TryParse(d[2], out kolicina) || kolicina < 0 ||
                        !int.TryParse(d[3], out broj) || broj < 0)
                        throw new FormatException($"red {r + 1}: neispravna knjiga \"{linija}\"");

                    noveKnjige.Add(new Knjiga(d[0], d[1], kolicina) { BrojIznajmljivanja = broj });
                }
                else if (sekcija == IZNAJMLJIVANJA)
                {
                    int clan, primeraka;
                    DateTime rok;
                    if (d.Length != 4 || d[0] == "" ||
                        !int.TryParse(d[1], out clan) ||
                        !DateTime.TryParseExact(d[2], FORMAT_DATUMA_FAJL, CultureInfo.InvariantCulture, DateTimeStyles.None, out rok) ||
                        !int.TryParse(d[3], out primeraka) || primeraka <= 0)
                        throw new FormatException($"red {r + 1}: neispravno iznajmljivanje \"{linija}\"");

                    novaIznajmljivanja.Add(new Iznajmljivanje(d[0], clan, rok, primeraka));
                }
                else if (sekcija == CLANOVI)
                {
                    int id;
                    if (!int.TryParse(linija, out id))
                        throw new FormatException($"red {r + 1}: neispravan clanski broj \"{linija}\"");

                    noviClanovi.Add(id);
                }
                else
                {
                    throw new FormatException($"red {r + 1}: podatak pre oznake sekcije");
                }
            }

            if (!imaKraj || pronadjeneSekcije.Count != 3)
                throw new FormatException("fajl nije potpun (nedostaje neka sekcija ili oznaka [KRAJ])");

            // Clan koji ima zaduzenje mora biti medju poznatim clanovima
            foreach (Iznajmljivanje i in novaIznajmljivanja)
            {
                if (!noviClanovi.Contains(i.Clan))
                    throw new FormatException($"iznajmljivanje za clana {i.Clan} koji nije u sekciji {CLANOVI}");
            }

            // Tek kada je ceo fajl ispravno procitan, podaci se prebacuju u evidencije servera
            knjige.AddRange(noveKnjige);
            iznajmljivanja.AddRange(novaIznajmljivanja);
            clanovi.UnionWith(noviClanovi);
        }

        #endregion
    }
}
