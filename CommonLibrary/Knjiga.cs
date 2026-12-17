using System;

namespace CommonLibrary
{
    [Serializable]
    public class Knjiga
    {
        public string Naslov { get; set; }
        public string Autor { get; set; }
        public int Kolicina { get; set; }

        // Broj uspesnih zahteva za iznajmljivanje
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
