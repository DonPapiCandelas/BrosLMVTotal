using System;
using System.Collections.Generic;
using System.Linq;
using BrosLMV.Bancos.Carga;
using BrosLMV.Bancos.Motor;
using Microsoft.Data.SqlClient;
using Xunit;

namespace BrosLMV.Bancos.Pruebas
{
    // En unas bases de Comercial las llaves (FinancialEntityID, EdoCtaID, ...) son int y en otras bigint. Bancos no debe depender de eso.
    // La prueba contra llaves int usa una copia desechable y SOLO corre si existe la variable de entorno BROSLMV_BANCOS_PRUEBA_INT con su
    // cadena de conexion; sin ella se omite (pasa sin ejecutarse). Los movimientos son inventados.
    [Collection("laboratorio")]
    public class LlavesIntTests
    {
        private static string CadenaInt() { var s = Environment.GetEnvironmentVariable("BROSLMV_BANCOS_PRUEBA_INT"); return string.IsNullOrWhiteSpace(s) ? null : s; }

        private static object Escalar(string cadena, string sql)
        {
            using (var cn = new SqlConnection(cadena)) { cn.Open(); using (var c = cn.CreateCommand()) { c.CommandText = sql; return c.ExecuteScalar(); } }
        }

        private static ComercialBanco Preparar(string cadena)
        {
            long empresa = Convert.ToInt64(Escalar(cadena, "SELECT TOP 1 BusinessEntityID FROM orgBusinessEntity WHERE IsOwned=1 ORDER BY BusinessEntityID"));
            var cb = new ComercialBanco(cadena, (int)empresa, 1);
            cb.Asegurar();
            return cb;
        }

        private static BancoMov Mov(int orden, DateTime f, decimal cargo, decimal abono)
        {
            return new BancoMov { Orden = orden, Fecha = f, Cargo = cargo, Abono = abono, Saldo = null, Descripcion = "PRUEBA SINTETICA " + orden, Tipo = "SPEI recibido", ClaveRastreo = "SINT" + orden };
        }

        [Fact]
        public void CuentasYLecturasPorCuentaFuncionanConLlavesInt()
        {
            string cad = CadenaInt(); if (cad == null) return;
            var cb = Preparar(cad);
            var cuentas = cb.Cuentas();
            Assert.True(cuentas.Count > 0);
            // una cuenta con movimientos: lo que se lee por cuenta no truena
            object id = Escalar(cad, "SELECT TOP 1 FinancialEntityID FROM docEdoCtaBanco WHERE DeletedOn IS NULL GROUP BY FinancialEntityID ORDER BY COUNT(*) DESC");
            if (id == null || id is DBNull) return;
            long cuenta = Convert.ToInt64(id);
            DateTime ultima = Convert.ToDateTime(Escalar(cad, "SELECT MAX(DateAffectation) FROM docEdoCtaBanco WHERE FinancialEntityID=" + cuenta + " AND DeletedOn IS NULL")).Date;
            var existentes = cb.Existentes(cuenta, ultima.AddDays(-400), ultima);
            Assert.True(existentes.Count > 0);
            Assert.NotNull(cb.SaldoAnterior(cuenta, ultima.AddDays(1)));
            Assert.True(cb.Renglones(ultima.AddDays(-30), cuenta).Count >= 0);
            Assert.NotNull(cb.Usuarios());
        }

        [Fact]
        public void CicloCompletoDeCargaYDeshacerConLlavesInt()
        {
            string cad = CadenaInt(); if (cad == null) return;
            var cb = Preparar(cad);
            // una cuenta de la empresa sin ningun renglon de estado de cuenta
            var vacia = cb.Cuentas().FirstOrDefault(x => Convert.ToInt32(Escalar(cad, "SELECT COUNT(*) FROM docEdoCtaBanco WHERE FinancialEntityID=" + x.Id)) == 0);
            if (vacia == null) return;
            var d = DateTime.Today.AddDays(-5);
            var movs = new List<BancoMov> { Mov(1, d, 0m, 100m), Mov(2, d, 30m, 0m), Mov(3, d.AddDays(1), 0m, 5m) };
            var r = cb.Cargar(vacia.Id, movs, "sintetico.csv", null, null);
            Assert.Equal(3, r.Cargados);
            Assert.Equal(3, Convert.ToInt32(Escalar(cad, "SELECT COUNT(*) FROM docEdoCtaBanco WHERE FinancialEntityID=" + vacia.Id + " AND DeletedOn IS NULL")));
            Assert.Equal(3, cb.Existentes(vacia.Id, d, d.AddDays(1)).Count);

            string msg = cb.DeshacerUltima();
            Assert.Contains("3", msg);
            Assert.Equal(0, Convert.ToInt32(Escalar(cad, "SELECT COUNT(*) FROM docEdoCtaBanco WHERE FinancialEntityID=" + vacia.Id + " AND DeletedOn IS NULL")));
            Assert.Equal(3, Convert.ToInt32(Escalar(cad, "SELECT COUNT(*) FROM docEdoCtaBanco WHERE FinancialEntityID=" + vacia.Id + " AND DeletedOn IS NOT NULL")));
        }
    }
}
