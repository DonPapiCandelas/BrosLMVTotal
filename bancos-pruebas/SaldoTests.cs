using System;
using System.Collections.Generic;
using System.Linq;
using BrosLMV.Bancos.Carga;
using BrosLMV.Bancos.Motor;
using Microsoft.Data.SqlClient;
using Xunit;

namespace BrosLMV.Bancos.Pruebas
{
    // El saldo corrido del estado de cuenta: la cuenta pura (sin base) y, contra el laboratorio BROSLMV_DESARROLLO, la carga, el atrasado, deshacer y recalcular.
    // Cada prueba de laboratorio crea su propia cuenta (con fechas de 2032) y la borra al terminar: no depende de lo que tenga el laboratorio.
    [Collection("laboratorio")]      // las pruebas del laboratorio no corren a la vez: «Deshacer última» actua sobre la ultima carga del usuario
    public class SaldoTests
    {
        // ---------- la cuenta pura ----------
        private static RenglonSaldo R(long id, int dia, decimal cargo, decimal abono, int? pos = null, decimal? balance = null, decimal? banco = null)
        {
            return new RenglonSaldo { EdoCtaId = id, Fecha = new DateTime(2032, 5, dia), Cargo = cargo, Abono = abono, Posicion = pos, Balance = balance, SaldoBanco = banco };
        }

        [Fact]
        public void ElOrdenEsDiaLuegoPosicionLuegoRenglon_YLosSinPosicionVanAlFinalDelDia()
        {
            var o = SaldoCalculo.Ordenar(new[] { R(5, 2, 0, 1, null), R(4, 2, 0, 1, 2), R(3, 2, 0, 1, 1), R(9, 1, 0, 1, 7), R(2, 2, 0, 1, null) });
            Assert.Equal(new long[] { 9, 3, 4, 2, 5 }, o.Select(x => x.EdoCtaId).ToArray());
        }

        [Fact]
        public void RecorrerSumaAbonosRestaCargosYSoloReportaLoQueCambia()
        {
            var res = new ResultadoSaldo();
            var o = SaldoCalculo.Ordenar(new[] { R(1, 1, 0, 100, 1, 1100m, 1100m), R(2, 1, 40, 0, 2, 0m, 1060m), R(3, 2, 0, 10, 1, null, 1075m) });
            var aj = SaldoCalculo.Recorrer(o, 1000m, res);
            Assert.Equal(1000m, res.Inicial); Assert.Equal(1070m, res.Final); Assert.Equal(110m, res.Abonos); Assert.Equal(40m, res.Cargos);
            Assert.Equal(2, aj.Count);                                         // el primero ya estaba bien
            Assert.Equal(new long[] { 2, 3 }, aj.Select(x => x.EdoCtaId).ToArray());
            Assert.Equal(1060m, aj[0].Nuevo); Assert.Equal(1070m, aj[1].Nuevo); Assert.Null(aj[1].Antes);
            Assert.Equal(1, res.Diferencias);                                  // el banco decia 1075 y sale 1070
            Assert.Equal(new DateTime(2032, 5, 2), res.PrimeraDiferenciaFecha); Assert.Equal(-5m, res.PrimeraDiferencia);
            Assert.Contains("1 renglón no coincide", res.TextoDiferencias);
        }

        [Fact]
        public void ElAnclaDelBancoDescuentaLosRenglonesSinSaldoQueVanAntes()
        {
            // un renglon manual (cargo 40) antes del primero que trae saldo del banco (1,100 despues de abonar 100)
            var o = SaldoCalculo.Ordenar(new[] { R(1, 1, 40, 0, 1), R(2, 1, 0, 100, 2, null, 1100m) });
            Assert.Equal(1040m, SaldoCalculo.AnclaDesdeBanco(o));
            Assert.Null(SaldoCalculo.AnclaDesdeBanco(SaldoCalculo.Ordenar(new[] { R(1, 1, 0, 5) })));
        }

        [Fact]
        public void ElComprobanteComparaElSaldoAnteriorMasMovimientosContraElSaldoFinalDelDocumento()
        {
            var c = new Comprobante { Leidos = 2, LeidosDepositosImp = 600m, LeidosRetirosImp = 100m, DeclSaldoInicial = 1000m, DeclSaldoFinal = 1500m, Cadena = CadenaSaldo.Verificada, ConSaldo = 2 };
            c.Evaluar();
            Assert.Equal(ComprobanteEstado.Cuadra, c.Estado);
            Assert.Contains(c.Confirmaciones, x => x.StartsWith("Cuadra con el saldo del estado de cuenta"));
            c = new Comprobante { Leidos = 2, LeidosDepositosImp = 600m, LeidosRetirosImp = 100m, DeclSaldoInicial = 1000m, DeclSaldoFinal = 1600m, Cadena = CadenaSaldo.Verificada, ConSaldo = 2 };
            c.Evaluar();
            Assert.Equal(ComprobanteEstado.NoCuadra, c.Estado);
            Assert.Contains(c.Motivos, x => x.StartsWith("El saldo anterior (1,000.00)") && x.Contains("saldo final 1,600.00"));
        }

        // ---------- laboratorio ----------
        private static string Cadena()
        {
            string cred = Conexion.CredencialDeLaTerminal();
            if (cred.Length == 0) return null;
            string servidor = "localhost\\COMPAC";
            foreach (var p in cred.Split(';')) { int i = p.IndexOf('='); if (i > 0 && (p.Substring(0, i).Trim().Equals("Server", StringComparison.OrdinalIgnoreCase) || p.Substring(0, i).Trim().Equals("Data Source", StringComparison.OrdinalIgnoreCase))) servidor = p.Substring(i + 1).Trim(); }
            return Conexion.Para(servidor, "BROSLMV_DESARROLLO");
        }

        private static ComercialBanco Laboratorio(out string cadena)
        {
            cadena = Cadena();
            if (cadena == null) return null;
            try { using (var cn = new SqlConnection(cadena)) { cn.Open(); using (var c = cn.CreateCommand()) { c.CommandText = "SELECT COUNT(*) FROM orgFinancialEntity"; c.ExecuteScalar(); } } }
            catch { return null; }
            var cb = new ComercialBanco(cadena, 1, 1);
            cb.Asegurar();
            return cb;
        }

        private static object Escalar(string cad, string sql, params object[] pares)
        {
            using (var cn = new SqlConnection(cad))
            {
                cn.Open();
                using (var c = cn.CreateCommand())
                {
                    c.CommandText = sql;
                    for (int i = 0; i + 1 < pares.Length; i += 2) c.Parameters.AddWithValue((string)pares[i], pares[i + 1]);
                    return c.ExecuteScalar();
                }
            }
        }

        // Una cuenta de la empresa solo para la prueba (tipo 1 = banco, 2 = tarjeta de credito).
        private static long CuentaNueva(string cad, int tipo = 1)
        {
            object dueno = Escalar(cad, "SELECT TOP 1 BusinessEntityID FROM orgBusinessEntity WHERE IsOwned=1");
            return Convert.ToInt64(Escalar(cad, "INSERT orgFinancialEntity(BusinessEntityID, FinancialEntityTypeID, FinancialEntityName, BankName, CLABE) VALUES(@b, @t, @n, N'Banco Prueba Saldo', N'014225655108767999'); SELECT SCOPE_IDENTITY()",
                "@b", dueno, "@t", tipo, "@n", "PRUEBA_SALDO_" + Guid.NewGuid().ToString("N").Substring(0, 8)));
        }

        private static void BorrarCuenta(string cad, long cuenta)
        {
            foreach (var sql in new[] {
                "DELETE FROM zzBrosSaldoAjuste WHERE EdoCtaID IN (SELECT EdoCtaID FROM docEdoCtaBanco WHERE FinancialEntityID=@c)",
                "DELETE FROM zzBrosEdoCtaBaja WHERE FinancialEntityID=@c", "DELETE FROM zzBrosEdoCtaCarga WHERE FinancialEntityID=@c", "DELETE FROM zzBrosSaldoInicial WHERE FinancialEntityID=@c",
                "DELETE FROM docEdoCtaBanco WHERE FinancialEntityID=@c", "DELETE FROM orgFinancialEntity WHERE FinancialEntityID=@c" })
                Escalar(cad, sql, "@c", cuenta);
        }

        private static BancoMov M(int orden, int mes, int dia, decimal cargo, decimal abono, decimal? saldo, string desc = "PRUEBA SALDO")
        {
            return new BancoMov { Orden = orden, Fecha = new DateTime(2032, mes, dia), Cargo = cargo, Abono = abono, Saldo = saldo, Descripcion = desc, Tipo = "SPEI", ClaveRastreo = "" };
        }

        private static GrupoACargar G(long cuenta, params BancoMov[] movs) { return new GrupoACargar { Cuenta = cuenta, Todos = movs.ToList() }; }

        // Balance y saldo del banco de cada renglon vigente, en el orden de la cuenta.
        private static List<decimal> Balances(string cad, long cuenta)
        {
            var l = new List<decimal>();
            using (var cn = new SqlConnection(cad))
            {
                cn.Open();
                using (var c = cn.CreateCommand())
                {
                    c.CommandText = @"SELECT e.Balance FROM docEdoCtaBanco e OUTER APPLY (SELECT TOP 1 x.Posicion FROM zzBrosEdoCtaCarga x WHERE x.EdoCtaID=e.EdoCtaID AND x.Deshecho=0 ORDER BY x.ID DESC) k
WHERE e.FinancialEntityID=@c AND e.DeletedOn IS NULL ORDER BY e.DateAffectation, ISNULL(k.Posicion, 2147483647), e.EdoCtaID";
                    c.Parameters.AddWithValue("@c", cuenta);
                    using (var r = c.ExecuteReader()) while (r.Read()) l.Add(Math.Round((decimal)r.GetDouble(0), 2));
                }
            }
            return l;
        }

        private static decimal[] D(params decimal[] x) { return x; }

        [Fact]
        public void UnaCargaConSaldoDelBancoDejaElBalanceCalculadoQueCoincideConElBanco()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                var r = cb.CargarGrupos(new[] { G(cta, M(1, 3, 3, 0, 1000m, 6000m), M(2, 3, 3, 250m, 0, 5750m), M(3, 3, 4, 0, 100m, 5850m)) }, "saldo1.csv", "HASH-SALDO-1", "bbva-txt");
                Assert.Equal(3, r.Cargados);
                var s = Assert.Single(r.Saldos);
                Assert.Equal(5000m, s.Inicial); Assert.Equal("saldo del banco", s.Origen); Assert.Equal(1100m, s.Abonos); Assert.Equal(250m, s.Cargos); Assert.Equal(5850m, s.Final);
                Assert.Equal(0, s.Diferencias); Assert.False(s.SinSaldoInicial);
                Assert.Equal(D(6000m, 5750m, 5850m), Balances(cad, cta).ToArray());
                // el saldo del banco queda aparte: la continuidad compara contra el del banco
                var previo = cb.SaldoAnterior(cta, new DateTime(2032, 3, 4));
                Assert.NotNull(previo); Assert.Equal(5750m, previo.Ultimo);
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void UnaDiferenciaContraElBancoSeDetectaConSuPrimeraFechaYSuImporte()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                var r = cb.CargarGrupos(new[] { G(cta, M(1, 3, 3, 0, 1000m, 6000m), M(2, 3, 4, 250m, 0, 5750m), M(3, 3, 5, 0, 100m, 5900m)) }, "dif.csv", "HASH-SALDO-DIF", "bbva-txt");
                var s = r.Saldos[0];
                Assert.Equal(1, s.Diferencias); Assert.Equal(new DateTime(2032, 3, 5), s.PrimeraDiferenciaFecha); Assert.Equal(-50m, s.PrimeraDiferencia);
                Assert.Equal(D(6000m, 5750m, 5850m), Balances(cad, cta).ToArray());      // el Balance es el calculado, no el del banco
                Assert.Equal(5900m, Convert.ToDecimal(Escalar(cad, "SELECT TOP 1 SaldoDespues FROM zzBrosEdoCtaCarga WHERE FinancialEntityID=@c ORDER BY ID DESC", "@c", cta)));
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void UnArchivoSinSaldoUsaElSaldoInicialCapturado_YSinNingunoAvisaYEmpiezaEnCero()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long conCaptura = CuentaNueva(cad), sin = CuentaNueva(cad);
            try
            {
                cb.GuardarSaldoInicial(conCaptura, new DateTime(2032, 4, 1), 1000m);
                var movs = new Func<BancoMov[]>(() => new[] { M(1, 4, 2, 0, 500m, null), M(2, 4, 2, 200m, 0, null), M(3, 4, 3, 0, 50m, null) });
                var r = cb.CargarGrupos(new[] { G(conCaptura, movs()) }, "hsbc1.csv", "HASH-SALDO-CAP", "hsbc");
                var s = r.Saldos[0];
                Assert.Equal(1000m, s.Inicial); Assert.StartsWith("saldo inicial capturado", s.Origen); Assert.False(s.SinSaldoInicial); Assert.Equal(1350m, s.Final);
                Assert.Equal(D(1500m, 1300m, 1350m), Balances(cad, conCaptura).ToArray());

                var r2 = cb.CargarGrupos(new[] { G(sin, movs()) }, "hsbc2.csv", "HASH-SALDO-SIN", "hsbc");
                Assert.True(r2.Saldos[0].SinSaldoInicial); Assert.Equal("sin saldo inicial", r2.Saldos[0].Origen);
                Assert.Equal(D(500m, 300m, 350m), Balances(cad, sin).ToArray());
            }
            finally { BorrarCuenta(cad, conCaptura); BorrarCuenta(cad, sin); }
        }

        [Fact]
        public void UnMovimientoAtrasadoRecalculaTodoLoPosterior_ElSaldoDelBancoQuedaComoEstabaYDeshacerDevuelveElBalance()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                // dias 3, 10 y 14 con saldo del banco; despues llega tarde un movimiento del dia 8
                cb.CargarGrupos(new[] { G(cta, M(1, 5, 3, 0, 100m, 1100m, "UNO"), M(2, 5, 10, 0, 200m, 1300m, "DOS"), M(3, 5, 14, 50m, 0, 1250m, "TRES")) }, "base.csv", "HASH-SALDO-BASE", "bbva-txt");
                Assert.Equal(D(1100m, 1300m, 1250m), Balances(cad, cta).ToArray());
                var r = cb.CargarGrupos(new[] { G(cta, M(1, 5, 8, 0, 30m, 1130m, "ATRASADO")) }, "tarde.csv", "HASH-SALDO-TARDE", "bbva-txt");
                var s = r.Saldos[0];
                Assert.Equal(new DateTime(2032, 5, 8), s.Desde); Assert.StartsWith("último saldo en Comercial", s.Origen);
                Assert.Equal(D(1100m, 1130m, 1330m, 1280m), Balances(cad, cta).ToArray());
                Assert.Equal(2, s.Ajustados);                                           // los dos posteriores (el del dia 8 ya entro con su saldo bueno)
                Assert.Equal(2, s.Diferencias); Assert.Equal(new DateTime(2032, 5, 10), s.PrimeraDiferenciaFecha); Assert.Equal(30m, s.PrimeraDiferencia);
                // lo que dio el banco no se toco
                Assert.Equal(2, Convert.ToInt32(Escalar(cad, "SELECT COUNT(*) FROM zzBrosEdoCtaCarga WHERE FinancialEntityID=@c AND SaldoDespues IN (1300, 1250)", "@c", cta)));

                string msg = cb.DeshacerUltima();
                Assert.Contains("1 renglones", msg); Assert.Contains("Se devolvió el saldo de 2 renglones", msg);
                Assert.Equal(D(1100m, 1300m, 1250m), Balances(cad, cta).ToArray());
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void SiAlguienCambioUnBalanceDespuesNoSeLeToca_ElRestoSeRecalculaAlDeshacer()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                cb.CargarGrupos(new[] { G(cta, M(1, 5, 3, 0, 100m, 1100m, "UNO"), M(2, 5, 10, 0, 200m, 1300m, "DOS"), M(3, 5, 14, 50m, 0, 1250m, "TRES")) }, "base2.csv", "HASH-SALDO-BASE2", "bbva-txt");
                cb.CargarGrupos(new[] { G(cta, M(1, 5, 8, 0, 30m, 1130m, "ATRASADO")) }, "tarde2.csv", "HASH-SALDO-TARDE2", "bbva-txt");
                Escalar(cad, "UPDATE docEdoCtaBanco SET Balance=999 WHERE FinancialEntityID=@c AND DateAffectation='2032-05-14'", "@c", cta);      // alguien lo cambio a mano
                string msg = cb.DeshacerUltima();
                Assert.Contains("1 renglones tenían un saldo cambiado", msg);
                Assert.Equal(D(1100m, 1300m, 1250m), Balances(cad, cta).ToArray());      // el cambiado se recalculo; los demas volvieron
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void UnArchivoPosteriorConMasMovimientosDelDiaRenumeraLosYaCargados()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                cb.GuardarSaldoInicial(cta, new DateTime(2032, 6, 8), 1000m);
                cb.CargarGrupos(new[] { G(cta, M(1, 6, 8, 0, 10m, null, "X"), M(2, 6, 8, 0, 20m, null, "Y")) }, "dia1.csv", "HASH-SALDO-D1", "hsbc");
                Assert.Equal(D(1010m, 1030m), Balances(cad, cta).ToArray());
                // el archivo nuevo trae el mismo dia con uno mas en medio: X (1), Z (2), Y (3)
                var g = G(cta, M(1, 6, 8, 0, 10m, null, "X"), M(2, 6, 8, 40m, 0, null, "Z"), M(3, 6, 8, 0, 20m, null, "Y"));
                var r = cb.CargarGrupos(new[] { g }, "dia2.csv", "HASH-SALDO-D2", "hsbc");
                Assert.Equal(1, r.Cargados); Assert.Equal(2, r.Omitidos);
                Assert.Equal(D(1010m, 970m, 990m), Balances(cad, cta).ToArray());          // X, Z, Y
                var pos = new List<int>();
                using (var cn = new SqlConnection(cad))
                {
                    cn.Open();
                    using (var c = cn.CreateCommand())
                    {
                        c.CommandText = "SELECT Posicion FROM zzBrosEdoCtaCarga WHERE FinancialEntityID=@c AND Deshecho=0 ORDER BY EdoCtaID"; c.Parameters.AddWithValue("@c", cta);
                        using (var rd = c.ExecuteReader()) while (rd.Read()) pos.Add(rd.GetInt32(0));
                    }
                }
                Assert.Equal(new[] { 1, 3, 2 }, pos.ToArray());                            // X, Y (renumerado de 2 a 3), Z
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void UnRenglonManualEntraAlRecorridoYSuBalanceTambienSeCalcula()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                cb.CargarGrupos(new[] { G(cta, M(1, 7, 3, 0, 100m, 1100m, "UNO")) }, "man1.csv", "HASH-SALDO-MAN1", "bbva-txt");
                // un renglon que metio otra herramienta (sin registro de Bancos), del dia 5
                Escalar(cad, "INSERT docEdoCtaBanco (OwnedBusinessEntityID, DateAffectation, FinancialEntityID, Description, Debit, Credit, Balance, CreatedOn, FinancialOperationID) VALUES (1, '2032-07-05', @c, N'MANUAL', 40, 0, 0, GETDATE(), 0)", "@c", cta);
                var r = cb.CargarGrupos(new[] { G(cta, M(1, 7, 10, 0, 200m, 1300m, "DOS")) }, "man2.csv", "HASH-SALDO-MAN2", "bbva-txt");
                Assert.Equal(D(1100m, 1060m, 1260m), Balances(cad, cta).ToArray());
                Assert.Equal(1, r.Saldos[0].Diferencias); Assert.Equal(-40m, r.Saldos[0].PrimeraDiferencia);       // el banco no sabia del manual
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void RecalcularAMano_PrimeroMuestraSinTocar_AplicaConLoteYSePuedeDeshacer()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                cb.CargarGrupos(new[] { G(cta, M(1, 8, 3, 0, 100m, 1100m, "UNO"), M(2, 8, 4, 30m, 0, 1070m, "DOS"), M(3, 8, 5, 0, 5m, 1075m, "TRES")) }, "rec.csv", "HASH-SALDO-REC", "bbva-txt");
                Escalar(cad, "UPDATE docEdoCtaBanco SET Balance=0 WHERE FinancialEntityID=@c", "@c", cta);          // como las cuentas cargadas antes de esta version
                var vista = cb.PrevisualizarRecalculo(cta, new DateTime(2032, 8, 1));
                Assert.Equal(3, vista.Ajustados); Assert.False(vista.Aplicado); Assert.Equal("saldo del banco", vista.Origen); Assert.Equal(1075m, vista.Final);
                Assert.Equal(D(0m, 0m, 0m), Balances(cad, cta).ToArray());                                           // la vista previa no escribio nada
                var r = cb.RecalcularSaldo(cta, new DateTime(2032, 8, 1));
                Assert.True(r.Aplicado); Assert.Equal(D(1100m, 1070m, 1075m), Balances(cad, cta).ToArray());
                Assert.Contains("Se restauró el saldo de 3 renglones", cb.DeshacerRecalculo());
                Assert.Equal(D(0m, 0m, 0m), Balances(cad, cta).ToArray());
                Assert.Contains("No hay recálculos", cb.DeshacerRecalculo());
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void LasCopiasRepetidasSiguenDetectandoseYAlDarlasDeBajaElSaldoSeRecalcula()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad);
            try
            {
                // el mismo deposito cargado tres veces por otro cargador (sin revalidar) y uno distinto despues
                for (int i = 0; i < 3; i++) cb.Cargar(cta, new[] { M(1, 9, 2, 0, 777m, 7777m, "SPEI REPETIDO") }, "rep" + i + ".csv", "HASH-SALDO-REP" + i, "bbva-txt");
                cb.Cargar(cta, new[] { M(1, 9, 3, 0, 5m, 7782m, "OTRO") }, "otro.csv", "HASH-SALDO-OTRO", "bbva-txt");
                Assert.Equal(D(7777m, 8554m, 9331m, 9336m), Balances(cad, cta).ToArray());
                var g = Assert.Single(cb.DuplicadosExistentes(new DateTime(2032, 9, 1), cta));
                Assert.Equal(2, g.Sobrantes.Count);
                Assert.Contains("2 renglones", cb.DarDeBajaDuplicados(g.Sobrantes.Select(x => x.EdoCtaId)));
                Assert.Equal(D(7777m, 7782m), Balances(cad, cta).ToArray());
                Assert.Contains("2 renglones", cb.RestaurarUltimaBaja());
                Assert.Equal(D(7777m, 8554m, 9331m, 9336m), Balances(cad, cta).ToArray());
            }
            finally { BorrarCuenta(cad, cta); }
        }

        [Fact]
        public void EnUnaTarjetaDeCreditoLaDeudaDelBancoSeComparaConElSignoCambiado()
        {
            string cad; var cb = Laboratorio(out cad); if (cb == null) return;
            long cta = CuentaNueva(cad, 2);
            try
            {
                // el banco da la deuda en positivo: sube con los cargos y baja con los pagos
                var g = G(cta, M(1, 10, 3, 100m, 0, 100m, "COMPRA"), M(2, 10, 4, 50m, 0, 150m, "COMPRA"), M(3, 10, 5, 0, 30m, 120m, "PAGO"));
                g.SaldoDeuda = true;
                var s = cb.CargarGrupos(new[] { g }, "tc.csv", "HASH-SALDO-TC", "tc").Saldos[0];
                Assert.Equal(0m, s.Inicial); Assert.Equal(-120m, s.Final); Assert.Equal(0, s.Diferencias);
                Assert.Equal(D(-100m, -150m, -120m), Balances(cad, cta).ToArray());
            }
            finally { BorrarCuenta(cad, cta); }
        }
    }
}
