using System;

namespace CommonLibrary
{
    [Serializable]
    public class Iznajmljivanje
    {
        public string Knjiga { get; set; }           // naslov i autor, npr. "Na Drini cuprija - Ivo Andric"
        public int Clan { get; set; }                // jedinstveni broj clana (klijenta)
        public DateTime DatumVracanja { get; set; }  // dve nedelje od dana iznajmljivanja
        public int BrojPrimeraka { get; set; }

        public Iznajmljivanje() { }

        public Iznajmljivanje(string knjiga, int clan, DateTime datumVracanja, int brojPrimeraka)
        {
            Knjiga = knjiga;
            Clan = clan;
            DatumVracanja = datumVracanja;
            BrojPrimeraka = brojPrimeraka;
        }

        // Jedinstven nacin zapisa knjige u polju Knjiga (koristi se na serveru i na klijentu)
        public static string OpisKnjige(string naslov, string autor)
        {
            return $"{naslov} - {autor}";
        }
    }
}
