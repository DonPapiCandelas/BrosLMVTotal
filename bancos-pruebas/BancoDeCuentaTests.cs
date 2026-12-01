using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BrosLMV.Bancos.Carga;
using Xunit;

namespace BrosLMV.Bancos.Pruebas
{
    // El banco del archivo contra el de la cuenta elegida, y la franja de veredicto que sale de ahi.
    public class BancoDeCuentaTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "bancos_prueba_" + Guid.NewGuid().ToString("N"));
        public BancoDeCuentaTests() { Directory.CreateDirectory(_dir); }
        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private static readonly BuscarExistentes Nada = (c, d, h) => new List<Existente>();

        private const string BbvaTxt =
            "Día\tConcepto / Referencia\tcargo\tAbono\tSaldo\n" +
            "15-06-2026\tSPEI ENVIADO SANTANDER/0045504497  014 0150626PAGO DE NOMINA\t4,725.60\t\t12,332.36\n" +
            "04-06-2026\tSPEI RECIBIDOFONDEADORA/0112167392  699 5541089TRASPASO ENTRE CUENTAS\t\t15,000.00\t17,057.96\n" +
            "03-06-2026\tIVA COM SERV BCA INTERNET/IVA COM SERV BC\t2.08\t\t2,057.96\n";

        private string Archivo(string nombre, string contenido) { string r = Path.Combine(_dir, nombre); File.WriteAllText(r, contenido, new System.Text.UTF8Encoding(false)); return r; }

        [Theory]
        [InlineData("BBVA", "Bancomer", "Cuenta 1", true)]
        [InlineData("Bancomer", "BBVA BANCOMER", "Cuenta 1", true)]
        [InlineData("Banamex", "Citibanamex", "Cuenta 1", true)]
        [InlineData("Citibanamex", "BANAMEX", "", true)]
        [InlineData("Banamex", "BBVA", "Cuenta 1", false)]
        [InlineData("Santander", "Banorte", "Nómina", false)]
        [InlineData("HSBC", "", "Cuenta HSBC operación", true)]       // sin banco en Comercial se usa el nombre de la cuenta
        [InlineData("BBVA", "", "Cuenta Banamex ventas", false)]
        [InlineData("Banbajío", "BanBajio", "", true)]                 // sin acentos ni mayusculas
        public void CompararBancosNormalizado(string archivo, string bancoCuenta, string nombreCuenta, bool coincide)
        {
            var c = new CuentaBanco { Id = 1, Nombre = nombreCuenta, Banco = bancoCuenta };
            Assert.Equal(coincide, BancoDeCuenta.Coincide(archivo, c));
        }

        [Fact]
        public void SiNoSePuedeSaberElBancoNoSeOpina()
        {
            Assert.Null(BancoDeCuenta.Coincide("BBVA", new CuentaBanco { Id = 1, Nombre = "Caja chica", Banco = "" }));
            Assert.Null(BancoDeCuenta.Coincide("", new CuentaBanco { Id = 1, Nombre = "BBVA", Banco = "BBVA" }));
            Assert.Null(BancoDeCuenta.Coincide("BBVA", null));
            Assert.Equal("", BancoDeCuenta.Aviso("BBVA", new CuentaBanco { Id = 1, Nombre = "Caja chica" }));
        }

        [Fact]
        public void ElAvisoNombraLosDosBancos()
        {
            var c = new CuentaBanco { Id = 1, Nombre = "Ventas", Banco = "BBVA BANCOMER" };
            Assert.Equal("El archivo es de Banamex y la cuenta elegida es de BBVA. Elige la cuenta correcta.", BancoDeCuenta.Aviso("Citibanamex", c));
            Assert.Equal("", BancoDeCuenta.Aviso("Bancomer", c));
        }

        [Fact]
        public void UnArchivoEnLaCuentaDeOtroBancoNoSeCargaSinConfirmar()
        {
            var bbva = new CuentaBanco { Id = 1, Nombre = "BBVA OPERACION", Banco = "BBVA BANCOMER", Numero = "0123456789" };
            var banamex = new CuentaBanco { Id = 2, Nombre = "Banamex ventas", Banco = "Citibanamex", Numero = "999" };
            var a = Analizador.Analizar(Archivo("mov.txt", BbvaTxt), null, new List<CuentaBanco> { bbva, banamex }, Nada);
            Analizador.Asignar(a, a.Grupos[0], banamex, Nada);
            Assert.Equal(EstadoArchivo.Revisar, a.Estado);
            Assert.Equal("Banco distinto", a.Chip);
            Assert.Equal(NivelVeredicto.Rojo, a.Veredicto.Nivel);
            Assert.Equal("Banco distinto", a.Veredicto.Chip);
            Assert.Equal(AccionVeredicto.CasillaCuentaCorrecta, a.Veredicto.Accion);
            Assert.Contains("El archivo es de BBVA y la cuenta elegida es de Banamex", a.Veredicto.Frase);

            a.BancoDistintoConfirmado = true;
            Analizador.Reevaluar(a, Nada);
            Assert.Equal(EstadoArchivo.Listo, a.Estado);
            Assert.Equal(AccionVeredicto.CasillaCuentaCorrecta, a.Veredicto.Accion);       // la casilla sigue a la vista
            Assert.True(a.Veredicto.Marcada);
            Assert.NotEqual(NivelVeredicto.Verde, a.Veredicto.Nivel);

            // la cuenta del mismo banco no estorba
            Analizador.Asignar(a, a.Grupos[0], bbva, Nada);
            Assert.Equal("", a.AvisoBanco);
            Assert.Equal(EstadoArchivo.Listo, a.Estado);
            Assert.Equal(NivelVeredicto.Verde, a.Veredicto.Nivel);
        }

        [Fact]
        public void LaEtiquetaDeLaListaSigueAlVeredicto()
        {
            var a = new AnalisisArchivo { Estado = EstadoArchivo.SinVerificar, Chip = "Sin verificar", Comprobante = new BrosLMV.Bancos.Motor.Comprobante() };
            a.Comprobante.Motivos.Add("El archivo no trae saldos ni totales.");
            a.Grupos.Add(new GrupoCuenta { Cuenta = new CuentaBanco { Id = 1 } });
            var v = a.Veredicto;
            Assert.Equal(NivelVeredicto.Ambar, v.Nivel);
            Assert.Equal(AccionVeredicto.CasillaCargarSinComprobar, v.Accion);
            Assert.Contains("Cargar sin comprobar", v.Frase);
            a.Estado = EstadoArchivo.NoCuadra; a.Incompleto = "Faltan 3 depósitos.";
            Assert.Equal(NivelVeredicto.Rojo, a.Veredicto.Nivel);
            Assert.Equal(AccionVeredicto.CasillaCargarAunqueNoCuadre, a.Veredicto.Accion);
        }
    }
}
