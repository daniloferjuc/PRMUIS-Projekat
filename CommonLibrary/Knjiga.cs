using System;

namespace CommonLibrary
{
    [Serializable]
    public class Knjiga
    {
        public string Naslov { get; set; }
        public string Autor { get; set; }
        public int Kolicina { get; set; }

        // Broj uspesnih zahteva za iznajmljivanje (nezavisno od broja primeraka).
        // Potrebno za listu knjiga u zadatku 3, a uvecava se u zadatku 4.
        public int BrojIznajmljivanja { get; set; }

        public Knjiga() { }

        public Knjiga(string naslov, string autor, int kolicina)
        {
            Naslov = naslov;
            Autor = autor;
            Kolicina = kolicina;
        }

        public override string ToString()
        {
            return $"{Naslov} - {Autor} (kolicina: {Kolicina})";
        }
    }
}
