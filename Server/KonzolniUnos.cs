using System;
using System.Collections.Generic;
using System.Text;

namespace Server
{
    // Unos sa konzole taster po taster, da ne blokira glavnu petlju
    internal static class KonzolniUnos
    {
        // Provera odgovora: vraca opis greske, ili null ako je odgovor ispravan
        public delegate string Provera(string odgovor);

        static List<string> pitanja;
        static List<Provera> provere;
        static List<string> odgovori;
        static Action<List<string>> posleUnosa;
        static StringBuilder trenutniOdgovor = new StringBuilder();

        // Da li je u toku popunjavanje nekog unosa
        public static bool Aktivan
        {
            get { return pitanja != null; }
        }

        // Zapocinje unos, posleUnosa se poziva kad su sva polja popunjena
        public static void Zapocni(List<string> novaPitanja, List<Provera> noveProvere, Action<List<string>> akcija)
        {
            pitanja = novaPitanja;
            provere = noveProvere;
            odgovori = new List<string>();
            posleUnosa = akcija;
            trenutniOdgovor.Clear();
            Console.WriteLine("(Esc prekida unos)");
            Console.Write(pitanja[0]);
        }

        // Obradjuje jedan pritisnuti taster. Vraca true kada je unos zavrsen ili prekinut.
        public static bool ObradiTaster(ConsoleKeyInfo taster)
        {
            if (taster.Key == ConsoleKey.Escape)
            {
                Console.WriteLine("\nUnos je prekinut.");
                pitanja = null;
                return true;
            }

            if (taster.Key == ConsoleKey.Backspace)
            {
                if (trenutniOdgovor.Length > 0)
                {
                    trenutniOdgovor.Length--;
                    Console.Write("\b \b");
                }
                return false;
            }

            if (taster.Key != ConsoleKey.Enter)
            {
                if (!char.IsControl(taster.KeyChar))
                {
                    trenutniOdgovor.Append(taster.KeyChar);
                    Console.Write(taster.KeyChar);
                }
                return false;
            }

            // Enter: odgovor na trenutno pitanje je zavrsen
            Console.WriteLine();
            string odgovor = trenutniOdgovor.ToString().Trim();
            trenutniOdgovor.Clear();

            string greska = provere[odgovori.Count]?.Invoke(odgovor);
            if (greska != null)
            {
                Console.WriteLine(greska);
                Console.Write(pitanja[odgovori.Count]);   // isto pitanje ponovo
                return false;
            }

            odgovori.Add(odgovor);
            if (odgovori.Count < pitanja.Count)
            {
                Console.Write(pitanja[odgovori.Count]);   // sledece pitanje
                return false;
            }

            // Sva polja su popunjena
            Action<List<string>> akcija = posleUnosa;
            List<string> sviOdgovori = odgovori;
            pitanja = null;
            akcija(sviOdgovori);
            return true;
        }

        // Ponovo ispisuje pitanje i do sada uneti tekst
        public static void PonoviPitanje()
        {
            if (!Aktivan) return;
            Console.Write("\n" + pitanja[odgovori.Count] + trenutniOdgovor);
        }
    }
}
