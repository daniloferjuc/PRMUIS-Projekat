using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CommonLibrary;

namespace Klijent
{
    internal class Klijent
    {
        static int mojId;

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

            Socket tcpSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            IPEndPoint serverEP = new IPEndPoint(serverIP, Konstante.TCP_PORT);

            try
            {
                tcpSocket.Connect(serverEP);
                Console.WriteLine($"Povezan sa serverom {serverEP}.");

                TcpPoruke.Posalji(tcpSocket, Konstante.PRIJAVA);

                string odgovor = TcpPoruke.Primi(tcpSocket);
                if (odgovor == null)
                {
                    Console.WriteLine("Server je zatvorio vezu.");
                    tcpSocket.Close();
                    return;
                }

                // Odgovor je oblika "ID|12345"
                string[] delovi = odgovor.Split(Konstante.SEPARATOR);
                if (delovi.Length != 2 || delovi[0] != Konstante.ID)
                {
                    Console.WriteLine($"Neocekivan odgovor servera: {odgovor}");
                    tcpSocket.Close();
                    return;
                }

                mojId = int.Parse(delovi[1]);
                Console.WriteLine($"Uspesna prijava. Vas identifikacioni broj je {mojId}.");
            }
            catch (SocketException ex)
            {
                Console.WriteLine($"Greska pri povezivanju: {ex.Message}");
                tcpSocket.Close();
                Console.ReadKey();
                return;
            }

            #endregion

            #region Meni

            while (true)
            {
                Console.WriteLine("\n[0] izlaz");
                Console.Write("Izbor: ");
                string izbor = (Console.ReadLine() ?? "0").Trim();
                if (izbor == "0") break;
            }

            #endregion

            #region Zatvaranje

            Console.WriteLine("Klijent zavrsava sa radom.");
            tcpSocket.Shutdown(SocketShutdown.Both);
            tcpSocket.Close();

            #endregion
        }
    }
}
