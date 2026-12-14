namespace CommonLibrary
{
    // Vrednosti koje moraju biti iste i na serveru i na klijentu
    public static class Konstante
    {
        public const int TCP_PORT = 50001;   // PRISTUPNA uticnica (prijava i promene stanja)
        public const int UDP_PORT = 50002;   // INFO uticnica (upiti)
        public const int VELICINA_BAFERA = 4096;

        // Poruke (komande) koje klijent salje serveru
        public const string PRIJAVA = "PRIJAVA";

        // Odgovori servera
        public const string ID = "ID";

        public const char SEPARATOR = '|';
    }
}
