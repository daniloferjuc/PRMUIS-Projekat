using System;

namespace Server
{
    // Informacije koje server cuva o svakoj TCP vezi (zadatak 6)
    internal class PodaciKlijenta
    {
        public int Id { get; set; }                    // 0 dok klijent ne posalje PRIJAVA
        public string Adresa { get; set; }
        public DateTime VremePovezivanja { get; set; }
        public int BrojTcpZahteva { get; set; }        // iznajmljivanja i vracanja
        public int BrojUdpUpita { get; set; }          // provere i liste
        public bool ZatvoriPosleSlanja { get; set; }   // odbijena prijava: veza se zatvara kada se odgovor posalje

        public PodaciKlijenta(string adresa)
        {
            Id = 0;
            Adresa = adresa;
            VremePovezivanja = DateTime.Now;
            BrojTcpZahteva = 0;
            BrojUdpUpita = 0;
            ZatvoriPosleSlanja = false;
        }

        public bool Prijavljen
        {
            get { return Id != 0; }
        }
    }
}
