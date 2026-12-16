namespace CommonLibrary
{
    // Vrednosti koje moraju biti iste i na serveru i na klijentu
    public static class Konstante
    {
        public const int TCP_PORT = 50001;   // PRISTUPNA uticnica (prijava i promene stanja)
        public const int UDP_PORT = 50002;   // INFO uticnica (upiti)
        public const int VELICINA_BAFERA = 4096;
        public const int ROK_VRACANJA_DANA = 14;  // period vracanja knjige: dve nedelje
        public const string FORMAT_DATUMA = "dd.MM.yyyy.";

        // Poruke (komande) koje klijent salje serveru
        public const string PRIJAVA = "PRIJAVA";      // TCP: PRIJAVA (nov clan) ili PRIJAVA|id (postojeci clan)
        public const string IZNAJMI = "IZNAJMI";      // TCP: IZNAJMI|id|naslov|autor|brojPrimeraka
        public const string VRATI = "VRATI";          // TCP: VRATI|id|opisKnjige|brojPrimeraka
        public const string PROVERA = "PROVERA";      // UDP: PROVERA|id|naslov|autor
        public const string LISTA = "LISTA";          // UDP: LISTA|id

        // Odgovori servera
        public const string ID = "ID";                    // ID|12345
        public const string DOSTUPNA = "DOSTUPNA";        // DOSTUPNA|kolicina
        public const string NEDOSTUPNA = "NEDOSTUPNA";    // knjiga postoji, ali nema slobodnih primeraka
        public const string NE_POSTOJI = "NE_POSTOJI";    // knjiga ne postoji u biblioteci
        public const string GRESKA = "GRESKA";            // GRESKA|opis
        public const string OK = "OK";                    // OK|opisKnjige|yyyy-MM-dd (iznajmljivanje), OK (vracanje)

        public const char SEPARATOR = '|';
    }
}
