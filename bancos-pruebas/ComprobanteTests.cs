using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BrosLMV.Bancos.Carga;
using BrosLMV.Bancos.Motor;
using ClosedXML.Excel;
using Xunit;

namespace BrosLMV.Bancos.Pruebas
{
    // Comprobante de lectura: la app nunca dice «Listo» si no puede probar que leyo todo. Todo con archivos inventados.
    public class ComprobanteTests : IDisposable
    {
        private readonly string _dir = Path.Combine(Path.GetTempPath(), "bancos_comprobante_" + Guid.NewGuid().ToString("N"));
        public ComprobanteTests() { Directory.CreateDirectory(_dir); }
        public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

        private string Archivo(string nombre, string contenido) { string r = Path.Combine(_dir, nombre); File.WriteAllText(r, contenido, new System.Text.UTF8Encoding(false)); return r; }
        private static readonly BuscarExistentes Nada = (c, d, h) => new List<Existente>();
        private AnalisisArchivo Analizar(string nombre, string contenido) { return Analizador.Analizar(Archivo(nombre, contenido), null, new List<CuentaBanco>(), Nada); }

        private const string Cab = "Fecha,Concepto,Cargo,Abono,Saldo\n";

        [Fact]
        public void CsvConSaldosCompletosYConsistentes_Cuadra()
        {
            var a = Analizar("ok.csv", Cab + "2026-06-01,PAGO UNO,100.00,,900.00\n2026-06-02,DEPOSITO,,50.00,950.00\n2026-06-03,PAGO DOS,20.00,,930.00\n");
            Assert.Equal(ComprobanteEstado.Cuadra, a.Comprobante.Estado);
            Assert.Equal(CadenaSaldo.Verificada, a.Comprobante.Cadena);
            Assert.Equal(3, a.Comprobante.Leidos);
        }

        [Fact]
        public void CsvSinColumnaDeSaldo_QuedaSinVerificarYDiceLoQueFalta()
        {
            var a = Analizar("sin.csv", "Fecha,Concepto,Cargo,Abono\n2026-06-01,PAGO UNO,100.00,\n2026-06-02,DEPOSITO,,50.00\n");
            Assert.Equal(ComprobanteEstado.SinVerificar, a.Comprobante.Estado);
            Assert.Contains(a.Comprobante.Motivos, m => m.StartsWith("El archivo no trae saldos ni totales"));
        }

        [Fact]
        public void CsvConLaCadenaDeSaldoRota_NoCuadra()
        {
            var a = Analizar("rota.csv", Cab + "2026-06-01,PAGO UNO,100.00,,900.00\n2026-06-02,DEPOSITO,,50.00,999.00\n2026-06-03,PAGO DOS,20.00,,979.00\n");
            Assert.Equal(CadenaSaldo.Rota, a.Comprobante.Cadena);
            Assert.Equal(ComprobanteEstado.NoCuadra, a.Comprobante.Estado);
        }

        [Fact]
        public void CsvConColumnaDeCargoPeroSinAbono_DaErrorClaro()
        {
            var a = Analizar("cargo.csv", "Fecha,Concepto,Cargo,Saldo\n2026-06-01,PAGO UNO,100.00,900.00\n2026-06-02,PAGO DOS,20.00,880.00\n");
            Assert.Equal(EstadoArchivo.Error, a.Estado);
            Assert.Contains("columna de cargos pero no la de abonos", a.Mensaje);
        }

        [Fact]
        public void UnaFilaConImporteYFechaInvalida_QuedaEnDescartadosConSuMotivo()
        {
            var a = Analizar("fecha.csv", Cab + "2026-06-01,PAGO UNO,100.00,,900.00\n2026-06-02,DEPOSITO,,50.00,950.00\nmañana,PAGO RARO,70.00,,880.00\n2026-06-03,PAGO DOS,20.00,,930.00\n");
            var d = a.Comprobante.Descartados.FirstOrDefault(x => x.ParecioMovimiento);
            Assert.NotNull(d);
            Assert.Equal("fila 4", d.Donde);
            Assert.Contains("PAGO RARO", d.Texto);
            Assert.Contains("fecha", d.Motivo);
            Assert.Equal(ComprobanteEstado.SinVerificar, a.Comprobante.Estado);        // aunque lo demas cuadre
        }

        [Fact]
        public void UnLibroConDosHojasConDatos_RegistraLaSegundaComoIgnorada()
        {
            string ruta = Path.Combine(_dir, "dos.xlsx");
            using (var wb = new XLWorkbook())
            {
                var h1 = wb.AddWorksheet("Movimientos");
                string[] cab = { "Fecha", "Concepto", "Cargo", "Abono", "Saldo" };
                for (int i = 0; i < cab.Length; i++) h1.Cell(1, i + 1).Value = cab[i];
                h1.Cell(2, 1).Value = "2026-06-01"; h1.Cell(2, 2).Value = "PAGO UNO"; h1.Cell(2, 3).Value = 100; h1.Cell(2, 5).Value = 900;
                h1.Cell(3, 1).Value = "2026-06-02"; h1.Cell(3, 2).Value = "DEPOSITO"; h1.Cell(3, 4).Value = 50; h1.Cell(3, 5).Value = 950;
                var h2 = wb.AddWorksheet("Otra cuenta");
                h2.Cell(1, 1).Value = "2026-06-05"; h2.Cell(1, 2).Value = "PAGO TRES"; h2.Cell(1, 3).Value = 5;
                wb.SaveAs(ruta);
            }
            var a = Analizador.Analizar(ruta, null, new List<CuentaBanco>(), Nada);
            Assert.Equal(new[] { "Otra cuenta" }, a.Comprobante.HojasIgnoradas.ToArray());
            Assert.Equal(ComprobanteEstado.SinVerificar, a.Comprobante.Estado);
        }

        [Fact]
        public void SinVerificarNoEsListoHastaQueLaPersonaMarcaLaCasilla()
        {
            // mismo formato que BBVA (txt) pero sin columna de saldo: el banco se reconoce y la cuenta se confirma, solo falta la prueba
            string txt = "Día\tConcepto / Referencia\tcargo\tAbono\n" +
                "15-06-2026\tSPEI ENVIADO SANTANDER/0045504497  014 0150626PAGO DE NOMINA\t4,725.60\t\n" +
                "04-06-2026\tSPEI RECIBIDOFONDEADORA/0112167392  699 5541089TRASPASO ENTRE CUENTAS\t\t15,000.00\n";
            var cta = new CuentaBanco { Id = 1, Nombre = "BBVA OPERACION", Banco = "BBVA BANCOMER", Numero = "0123456789" };
            var a = Analizador.Analizar(Archivo("mov.txt", txt), null, new List<CuentaBanco> { cta }, Nada);
            Analizador.Asignar(a, a.Grupos[0], cta, Nada);
            Assert.Equal(ComprobanteEstado.SinVerificar, a.Comprobante.Estado);
            Assert.Equal(EstadoArchivo.SinVerificar, a.Estado);
            Assert.Equal("Sin verificar", a.Chip);
            a.CargarSinComprobar = true;
            Analizador.Reevaluar(a, Nada);
            Assert.Equal(EstadoArchivo.Listo, a.Estado);
            Assert.Equal("Listo · sin comprobar", a.Chip);
        }
    }
}
