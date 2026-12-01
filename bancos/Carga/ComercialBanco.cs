// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using BrosLMV.Bancos.Layouts;
using BrosLMV.Bancos.Motor;
using Microsoft.Data.SqlClient;

namespace BrosLMV.Bancos.Carga
{
    public class ResultadoCarga
    {
        public Guid Lote;
        public int Cargados;
        public int Omitidos;       // movimientos que ya estaban cuando se fue a guardar (los cargo alguien mas mientras tanto): no se insertaron
        public List<ResultadoSaldo> Saldos = new List<ResultadoSaldo>();   // por cuenta: saldo inicial, abonos, cargos, saldo final y diferencias contra el banco
    }

    // Los movimientos de UNA cuenta que se van a guardar. Todos = todo lo que trae el archivo para esa cuenta; Repetidos = lo que el analisis
    // ya reconocio como cargado. Al guardar se revalida con Todos (no con solo los nuevos: el emparejamiento por conteo necesita verlos todos).
    public class GrupoACargar
    {
        public long Cuenta;
        public List<BancoMov> Todos = new List<BancoMov>();
        public HashSet<BancoMov> Repetidos = new HashSet<BancoMov>();
        public bool? SaldoDeuda;   // el saldo del archivo es de deuda (tarjeta de credito: sube con los cargos); null = lo que diga el tipo de cuenta
    }

    // Saldos con que se puede arrancar la cuenta antes de una fecha (para la vista previa del analisis).
    public class SaldosConocidos
    {
        public decimal? Comercial;                   // Balance del ultimo renglon vigente anterior a la fecha (ya calculado)
        public DateTime ComercialFecha;
        public decimal? Capturado;                   // saldo inicial que capturo una persona (la fecha mas reciente que no pase de la del archivo)
        public DateTime CapturadoFecha;
    }

    // Una carga anterior del mismo archivo (mismo hash).
    public class CargaPrevia
    {
        public DateTime Fecha;
        public Guid Lote;
        public int UsuarioId;
        public string Usuario = "";
        public string Archivo = "";
        public int Movimientos;
        public string LoteCorto { get { return Lote.ToString("N").Substring(0, 8).ToUpperInvariant(); } }
    }

    // Otra herramienta que esta cargando renglones al estado de cuenta (no es BrosLMV Bancos).
    public class OtroCargador
    {
        public string Nombre = "";
        public int Renglones;
        public DateTime Desde, Hasta;
    }

    // Lo que Comercial ya tiene de una cuenta justo antes de la fecha de un archivo: para comprobar que el archivo continua donde se quedo la cuenta.
    public class SaldoPrevio
    {
        public DateTime Fecha;                       // ultimo dia con saldo anterior a la fecha del archivo
        public decimal Ultimo;                       // saldo con que termino ese dia
        public List<decimal> Saldos = new List<decimal>();    // saldos de ese dia y del dia del archivo: el saldo inicial del archivo debe ser uno de ellos
    }

    // Todo lo que el programa le hace a la base de la empresa. Los movimientos van al estado de cuenta NATIVO de Comercial
    // (docEdoCtaBanco: lo que se ve en Estados de cuenta); lo propio de BrosLMV (hora, rastreo, de que archivo vino, layouts,
    // configuracion) va en tablas zzBros* que Comercial ignora.
    public class ComercialBanco
    {
        private readonly string _cadena;
        private readonly int _empresa, _usuario;

        public ComercialBanco(string cadena, int empresa, int usuario) { _cadena = cadena; _empresa = empresa; _usuario = usuario; }

        private SqlConnection Abrir() { var cn = new SqlConnection(_cadena); cn.Open(); return cn; }

        private static SqlCommand Cmd(SqlConnection cn, string sql, SqlTransaction tx = null)
        {
            var c = cn.CreateCommand(); c.CommandText = sql; c.CommandTimeout = 60; if (tx != null) c.Transaction = tx; return c;
        }

        // ---------- tablas propias ----------
        public void Asegurar()
        {
            using (var cn = Abrir())
            using (var c = Cmd(cn, @"SET NOCOUNT ON;
IF OBJECT_ID('zzBrosEdoCtaCarga') IS NULL
CREATE TABLE zzBrosEdoCtaCarga (
    ID BIGINT IDENTITY PRIMARY KEY, Lote UNIQUEIDENTIFIER NOT NULL, Fecha DATETIME2 NOT NULL DEFAULT SYSDATETIME(), UserID INT NOT NULL,
    FinancialEntityID BIGINT NOT NULL, EdoCtaID BIGINT NOT NULL, Archivo NVARCHAR(260) NULL, Tipo NVARCHAR(60) NULL, ClaveRastreo NVARCHAR(100) NULL,
    RfcContraparte NVARCHAR(20) NULL, NombreContraparte NVARCHAR(200) NULL, Deshecho BIT NOT NULL DEFAULT 0);
IF COL_LENGTH('zzBrosEdoCtaCarga','Hora') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD Hora TIME NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','SaldoDespues') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD SaldoDespues DECIMAL(19,2) NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','LayoutId') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD LayoutId NVARCHAR(100) NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','ArchivoHash') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD ArchivoHash NVARCHAR(64) NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','BancoContraparte') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD BancoContraparte NVARCHAR(100) NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','ClabeContraparte') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD ClabeContraparte NVARCHAR(30) NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','Posicion') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD Posicion INT NULL;
IF COL_LENGTH('zzBrosEdoCtaCarga','SaldoDeuda') IS NULL ALTER TABLE zzBrosEdoCtaCarga ADD SaldoDeuda BIT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_zzBrosEdoCtaCarga_Lote' AND object_id=OBJECT_ID('zzBrosEdoCtaCarga'))
    CREATE INDEX IX_zzBrosEdoCtaCarga_Lote ON zzBrosEdoCtaCarga (Lote, Deshecho);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_zzBrosEdoCtaCarga_EdoCta' AND object_id=OBJECT_ID('zzBrosEdoCtaCarga'))
    CREATE INDEX IX_zzBrosEdoCtaCarga_EdoCta ON zzBrosEdoCtaCarga (EdoCtaID);
IF OBJECT_ID('zzBrosEdoCtaBaja') IS NULL
CREATE TABLE zzBrosEdoCtaBaja (
    ID BIGINT IDENTITY PRIMARY KEY, Lote UNIQUEIDENTIFIER NOT NULL, Fecha DATETIME2 NOT NULL DEFAULT SYSDATETIME(), UserID INT NOT NULL,
    EdoCtaID BIGINT NOT NULL, FinancialEntityID BIGINT NULL, DateAffectation DATETIME NULL, Debit FLOAT NULL, Credit FLOAT NULL, Balance FLOAT NULL,
    Description NVARCHAR(MAX) NULL, Reference NVARCHAR(255) NULL, CreatedOn DATETIME NULL, Motivo NVARCHAR(100) NULL, Restaurado BIT NOT NULL DEFAULT 0);
IF COL_LENGTH('zzBrosEdoCtaBaja','BajaOn') IS NULL ALTER TABLE zzBrosEdoCtaBaja ADD BajaOn DATETIME2 NULL;
IF COL_LENGTH('zzBrosEdoCtaBaja','DeletedByAntes') IS NULL ALTER TABLE zzBrosEdoCtaBaja ADD DeletedByAntes BIGINT NULL;
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_zzBrosEdoCtaBaja_Lote' AND object_id=OBJECT_ID('zzBrosEdoCtaBaja'))
    CREATE INDEX IX_zzBrosEdoCtaBaja_Lote ON zzBrosEdoCtaBaja (Lote, Restaurado);
IF OBJECT_ID('zzBrosSaldoAjuste') IS NULL
CREATE TABLE zzBrosSaldoAjuste (
    Id BIGINT IDENTITY PRIMARY KEY, Lote UNIQUEIDENTIFIER NOT NULL, EdoCtaID BIGINT NOT NULL, BalanceAntes FLOAT NULL, BalanceNuevo FLOAT NULL,
    Fecha DATETIME NOT NULL DEFAULT GETDATE(), UserID INT NOT NULL DEFAULT 0, Motivo NVARCHAR(100) NULL, Revertido BIT NOT NULL DEFAULT 0);
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_zzBrosSaldoAjuste_Lote' AND object_id=OBJECT_ID('zzBrosSaldoAjuste'))
    CREATE INDEX IX_zzBrosSaldoAjuste_Lote ON zzBrosSaldoAjuste (Lote, Revertido);
IF OBJECT_ID('zzBrosSaldoInicial') IS NULL
CREATE TABLE zzBrosSaldoInicial (
    Id BIGINT IDENTITY PRIMARY KEY, FinancialEntityID BIGINT NOT NULL, OwnedBusinessEntityID BIGINT NULL, Fecha DATE NOT NULL, Saldo DECIMAL(18,2) NOT NULL,
    UserID INT NOT NULL DEFAULT 0, CreatedOn DATETIME NOT NULL DEFAULT GETDATE());
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name='IX_zzBrosSaldoInicial_Cuenta' AND object_id=OBJECT_ID('zzBrosSaldoInicial'))
    CREATE INDEX IX_zzBrosSaldoInicial_Cuenta ON zzBrosSaldoInicial (FinancialEntityID, Fecha);
IF OBJECT_ID('zzBrosBancoLayout') IS NULL
CREATE TABLE zzBrosBancoLayout (Id NVARCHAR(100) NOT NULL, Version INT NOT NULL, Json NVARCHAR(MAX) NOT NULL, Fecha DATETIME2 NOT NULL DEFAULT SYSDATETIME(), UserID INT NOT NULL DEFAULT 0, Activo BIT NOT NULL DEFAULT 1, PRIMARY KEY (Id, Version));
IF OBJECT_ID('zzBrosBancoConfig') IS NULL
CREATE TABLE zzBrosBancoConfig (Clave NVARCHAR(100) NOT NULL PRIMARY KEY, Valor NVARCHAR(MAX) NULL);"))
                c.ExecuteNonQuery();
        }

        // ---------- cuentas ----------
        public List<CuentaBanco> Cuentas()
        {
            var lista = new List<CuentaBanco>();
            using (var cn = Abrir())
            using (var c = Cmd(cn, @"SELECT f.FinancialEntityID, ISNULL(f.FinancialEntityName,''), ISNULL(NULLIF(f.FinancialEntityNumber,''), ISNULL(f.CreditCardNumber,'')), ISNULL(f.CLABE,''), ISNULL(f.BankName,''),
 ISNULL(cu.IntlSymbol,''), f.FinancialEntityTypeID,
 (SELECT TOP 1 e.Balance FROM docEdoCtaBanco e WHERE e.FinancialEntityID=f.FinancialEntityID AND e.DeletedOn IS NULL ORDER BY e.DateAffectation DESC, e.EdoCtaID DESC),
 (SELECT TOP 1 e.DateAffectation FROM docEdoCtaBanco e WHERE e.FinancialEntityID=f.FinancialEntityID AND e.DeletedOn IS NULL ORDER BY e.DateAffectation DESC, e.EdoCtaID DESC)
FROM orgFinancialEntity f LEFT JOIN engRefCurrency cu ON cu.CurrencyID=f.CurrencyID
WHERE f.FinancialEntityTypeID IN (1,2) AND f.DeletedOn IS NULL
  -- solo las cuentas de la empresa: Comercial guarda en la misma tabla las cuentas de cada proveedor y cliente (cientos en una base real)
  AND EXISTS (SELECT 1 FROM orgBusinessEntity b WHERE b.BusinessEntityID = f.BusinessEntityID AND b.IsOwned = 1)
ORDER BY f.FinancialEntityName"))
            using (var r = c.ExecuteReader())
                while (r.Read())
                    lista.Add(new CuentaBanco
                    {
                        Id = Id(r, 0), Nombre = r.GetString(1), Numero = r.GetString(2), Clabe = r.GetString(3), Banco = r.GetString(4), Moneda = r.GetString(5), Tipo = Convert.ToInt32(r.GetValue(6)),
                        UltimoSaldo = r.IsDBNull(7) ? (decimal?)null : Math.Round((decimal)Convert.ToDouble(r.GetValue(7)), 2), UltimaFecha = r.IsDBNull(8) ? (DateTime?)null : r.GetDateTime(8)
                    });
            return lista;
        }

        // ---------- lo que ya esta cargado ----------
        public List<Existente> Existentes(long cuenta, DateTime desde, DateTime hasta)
        {
            using (var cn = Abrir()) return LeerExistentes(cn, null, cuenta, desde, hasta);
        }

        // El saldo es el que dio el BANCO (zzBrosEdoCtaCarga.SaldoDespues) cuando el renglon lo cargo Bancos: el Balance nativo puede ser un saldo
        // calculado por Comercial. En renglones que no cargo Bancos se usa el Balance.
        private static List<Existente> LeerExistentes(SqlConnection cn, SqlTransaction tx, long cuenta, DateTime desde, DateTime hasta)
        {
            var lista = new List<Existente>();
            using (var c = Cmd(cn, @"SELECT e.EdoCtaID, e.DateAffectation, ISNULL(e.Debit,0), ISNULL(e.Credit,0), CASE WHEN c.ID IS NULL THEN e.Balance ELSE c.SaldoDespues END, c.Hora, c.ClaveRastreo
FROM docEdoCtaBanco e OUTER APPLY (SELECT TOP 1 x.ID, x.Hora, x.ClaveRastreo, x.SaldoDespues FROM zzBrosEdoCtaCarga x WHERE x.EdoCtaID = e.EdoCtaID AND x.Deshecho = 0 ORDER BY x.ID DESC) c
WHERE e.FinancialEntityID=@c AND e.DeletedOn IS NULL AND e.DateAffectation >= @a AND e.DateAffectation < @b", tx))
            {
                c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@a", desde.Date); c.Parameters.AddWithValue("@b", hasta.Date.AddDays(1));
                using (var r = c.ExecuteReader())
                    while (r.Read())
                        lista.Add(new Existente
                        {
                            EdoCtaId = Id(r, 0), Fecha = r.GetDateTime(1).Date, Cargo = Dinero(r.GetValue(2)), Abono = Dinero(r.GetValue(3)),
                            Saldo = r.IsDBNull(4) ? (decimal?)null : Dinero(r.GetValue(4)), Hora = r.IsDBNull(5) ? (TimeSpan?)null : (TimeSpan)r.GetValue(5), Rastreo = r.IsDBNull(6) ? "" : r.GetString(6)
                        });
            }
            return lista;
        }

        // Las llaves de Comercial son bigint en unas bases e int en otras: nunca se lee con GetInt64/GetInt32 ni con un cast directo.
        private static long Id(IDataRecord r, int i) { return Convert.ToInt64(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture); }
        private static int Ent(IDataRecord r, int i) { return Convert.ToInt32(r.GetValue(i), System.Globalization.CultureInfo.InvariantCulture); }
        private static long Escalar(object o) { return Convert.ToInt64(o, System.Globalization.CultureInfo.InvariantCulture); }

        private static decimal Dinero(object o) { return Math.Round((decimal)Convert.ToDouble(o, System.Globalization.CultureInfo.InvariantCulture), 2); }

        // null = ese archivo (por su hash) no se ha cargado, o su carga ya se deshizo. Si se cargo, dice cuando, en que lote y quien.
        public CargaPrevia ArchivoYaCargado(string archivoHash)
        {
            if (string.IsNullOrEmpty(archivoHash)) return null;
            using (var cn = Abrir())
            using (var c = Cmd(cn, @"SELECT TOP 1 l.Lote, l.Fecha, l.UserID, ISNULL(u.UserName,''), ISNULL(l.Archivo,''),
 (SELECT COUNT(*) FROM zzBrosEdoCtaCarga y WHERE y.Lote = l.Lote AND y.ArchivoHash = l.ArchivoHash AND y.Deshecho = 0)
FROM zzBrosEdoCtaCarga l LEFT JOIN engUser u ON u.UserID = l.UserID
WHERE l.ArchivoHash=@h AND l.Deshecho=0 ORDER BY l.ID DESC"))
            {
                c.Parameters.AddWithValue("@h", archivoHash);
                using (var r = c.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    return new CargaPrevia { Lote = r.GetGuid(0), Fecha = r.GetDateTime(1), UsuarioId = Convert.ToInt32(r.GetValue(2)), Usuario = r.GetString(3), Archivo = r.GetString(4), Movimientos = Ent(r, 5) };
                }
            }
        }

        // ---------- carga ----------
        // Todo o nada. Estas dos formas (Cargar / CargarGrupos con pares) insertan TAL CUAL lo que reciben, SIN revalidar contra lo que ya hay:
        // quien llama ya filtro con Duplicados.Marcar. Las usan las pruebas para fabricar renglones repetidos a proposito.
        public ResultadoCarga Cargar(long cuenta, IEnumerable<BancoMov> movs, string archivo, string archivoHash, string layoutId)
        {
            return CargarGrupos(new[] { new KeyValuePair<long, IEnumerable<BancoMov>>(cuenta, movs) }, archivo, archivoHash, layoutId);
        }

        public ResultadoCarga CargarGrupos(IEnumerable<KeyValuePair<long, IEnumerable<BancoMov>>> grupos, string archivo, string archivoHash, string layoutId)
        {
            return CargarNucleo(grupos.Select(g => new GrupoACargar { Cuenta = g.Key, Todos = g.Value.ToList() }).ToList(), false, archivo, archivoHash, layoutId);
        }

        // La carga de la bandeja: en la MISMA transaccion, por cada cuenta, se toma un candado (sp_getapplock) y se vuelve a leer lo que ya hay
        // en esa cuenta y rango de fechas; se corre Duplicados.Marcar otra vez y solo se inserta lo que siga siendo nuevo. Lo que alguien mas
        // cargo mientras tanto se cuenta en ResultadoCarga.Omitidos. Un archivo puede traer varias cuentas (Monex: una por divisa): todas en la
        // misma transaccion, o ninguna.
        public ResultadoCarga CargarGrupos(IEnumerable<GrupoACargar> grupos, string archivo, string archivoHash, string layoutId)
        {
            return CargarNucleo(grupos.ToList(), true, archivo, archivoHash, layoutId);
        }

        // Candado por cuenta (no UPDLOCK/HOLDLOCK sobre docEdoCtaBanco): un candado de aplicacion solo estorba a otra carga de Bancos de esa MISMA
        // cuenta; un bloqueo de rango sobre la tabla nativa podria detener a Comercial mientras alguien captura. Se libera solo al terminar la
        // transaccion. Se piden en orden de cuenta para que dos cargas con varias cuentas no se esperen una a la otra en circulo.
        private static void TomarCandadoDeCuenta(SqlConnection cn, SqlTransaction tx, long cuenta)
        {
            using (var c = Cmd(cn, "DECLARE @r INT; EXEC @r = sp_getapplock @Resource=@res, @LockMode='Exclusive', @LockOwner='Transaction', @LockTimeout=30000; SELECT @r;", tx))
            {
                c.Parameters.AddWithValue("@res", "BrosBancos.Carga.Cuenta." + cuenta.ToString(System.Globalization.CultureInfo.InvariantCulture));
                int r = Convert.ToInt32(c.ExecuteScalar());
                if (r < 0) throw new InvalidOperationException("Otra carga está guardando movimientos en esta misma cuenta y no terminó a tiempo. Intenta de nuevo en un momento.");
            }
        }

        private ResultadoCarga CargarNucleo(List<GrupoACargar> grupos, bool revalidar, string archivo, string archivoHash, string layoutId)
        {
            var lote = Guid.NewGuid(); int n = 0, omitidos = 0;
            var saldos = new List<ResultadoSaldo>();
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    foreach (var grupo in revalidar ? grupos.OrderBy(g => g.Cuenta).ToList() : grupos)
                    {
                    long cuenta = grupo.Cuenta;
                    List<BancoMov> aInsertar = grupo.Todos.Where(m => !grupo.Repetidos.Contains(m)).ToList();
                    var parejas = new Dictionary<BancoMov, Existente>();
                    if (aInsertar.Count > 0) TomarCandadoDeCuenta(cn, tx, cuenta);
                    if (revalidar && aInsertar.Count > 0)
                    {
                        parejas = Duplicados.Emparejar(grupo.Todos, LeerExistentes(cn, tx, cuenta, grupo.Todos.Min(x => x.Fecha), grupo.Todos.Max(x => x.Fecha)));
                        int previstos = aInsertar.Count;
                        aInsertar = aInsertar.Where(m => !parejas.ContainsKey(m)).ToList();
                        omitidos += previstos - aInsertar.Count;
                    }
                    // Posicion = lugar del movimiento dentro de su dia segun el archivo (el orden del archivo ya es cronologico: Interpretar lo ordena).
                    var posicion = new Dictionary<BancoMov, int>();
                    foreach (var dia in grupo.Todos.GroupBy(x => x.Fecha.Date))
                    {
                        int k = 0;
                        foreach (var m in dia.OrderBy(x => x.Orden)) posicion[m] = ++k;
                    }
                    DateTime? desde = null;
                    foreach (var m in aInsertar.OrderBy(x => x.Fecha).ThenBy(x => x.Orden))
                    {
                        long id;
                        using (var c = Cmd(cn, @"SET NOCOUNT ON; INSERT INTO docEdoCtaBanco (OwnedBusinessEntityID, DateAffectation, FinancialEntityID, Description, Debit, Credit, Balance, Reference, CreatedOn, CreatedBy, UserID, FinancialOperationID)
OUTPUT inserted.EdoCtaID VALUES (@emp, @f, @c, @d, @deb, @cre, @bal, @ref, GETDATE(), @u, @u, 0)", tx))
                        {
                            string desc = (m.Descripcion + (m.Detalle.Length > 0 && !m.Descripcion.Contains(m.Detalle) ? " " + m.Detalle : "")).Trim();
                            c.Parameters.AddWithValue("@emp", _empresa); c.Parameters.AddWithValue("@f", m.Fecha.Date); c.Parameters.AddWithValue("@c", cuenta);
                            c.Parameters.AddWithValue("@d", Corto(desc, 255)); c.Parameters.AddWithValue("@deb", (double)m.Cargo); c.Parameters.AddWithValue("@cre", (double)m.Abono);
                            // el saldo del banco queda aparte (zzBrosEdoCtaCarga.SaldoDespues); aqui va un valor provisional y enseguida se recalcula el saldo corrido de la cuenta
                            c.Parameters.AddWithValue("@bal", m.Saldo.HasValue ? (double)m.Saldo.Value : 0.0);
                            c.Parameters.AddWithValue("@ref", Corto(m.Referencia.Length > 0 ? m.Referencia : m.ClaveRastreo, 255)); c.Parameters.AddWithValue("@u", _usuario);
                            id = Escalar(c.ExecuteScalar());
                        }
                        using (var c = Cmd(cn, @"SET NOCOUNT ON; INSERT INTO zzBrosEdoCtaCarga (Lote, UserID, FinancialEntityID, EdoCtaID, Archivo, Tipo, ClaveRastreo, RfcContraparte, NombreContraparte, Hora, SaldoDespues, LayoutId, ArchivoHash, BancoContraparte, ClabeContraparte, Posicion, SaldoDeuda)
VALUES (@l,@u,@c,@e,@a,@t,@k,@r,@n,@h,@s,@ly,@ah,@bc,@cl,@p,@sd)", tx))
                        {
                            c.Parameters.AddWithValue("@l", lote); c.Parameters.AddWithValue("@u", _usuario); c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@e", id);
                            c.Parameters.AddWithValue("@a", Corto(archivo, 260)); c.Parameters.AddWithValue("@t", Corto(m.Tipo, 60)); c.Parameters.AddWithValue("@k", Corto(m.ClaveRastreo, 100));
                            c.Parameters.AddWithValue("@r", Corto(m.RfcContraparte, 20)); c.Parameters.AddWithValue("@n", Corto(m.NombreContraparte, 200));
                            c.Parameters.Add("@h", SqlDbType.Time).Value = m.Hora.HasValue ? (object)m.Hora.Value : DBNull.Value;
                            c.Parameters.Add("@s", SqlDbType.Decimal).Value = m.Saldo.HasValue ? (object)m.Saldo.Value : DBNull.Value;
                            c.Parameters.AddWithValue("@ly", (object)layoutId ?? DBNull.Value); c.Parameters.AddWithValue("@ah", (object)archivoHash ?? DBNull.Value);
                            c.Parameters.AddWithValue("@bc", Corto(m.BancoContraparte, 100)); c.Parameters.AddWithValue("@cl", Corto(m.ClabeContraparte, 30));
                            c.Parameters.AddWithValue("@p", posicion[m]);
                            c.Parameters.Add("@sd", SqlDbType.Bit).Value = grupo.SaldoDeuda.HasValue ? (object)grupo.SaldoDeuda.Value : DBNull.Value;
                            c.ExecuteNonQuery();
                        }
                        n++;
                        if (!desde.HasValue || m.Fecha.Date < desde.Value) desde = m.Fecha.Date;
                    }
                    // Un archivo posterior puede traer un dia que ya existia con mas movimientos (uno atrasado): los renglones ya emparejados toman el orden del archivo nuevo.
                    if (aInsertar.Count > 0)
                        foreach (var par in parejas)
                        {
                            using (var c = Cmd(cn, @"SET NOCOUNT ON; UPDATE zzBrosEdoCtaCarga SET Posicion=@p
WHERE ID = (SELECT TOP 1 ID FROM zzBrosEdoCtaCarga WHERE EdoCtaID=@e AND Deshecho=0 ORDER BY ID DESC) AND ISNULL(Posicion,-1) <> @p; SELECT @@ROWCOUNT;", tx))
                            {
                                c.Parameters.AddWithValue("@p", posicion[par.Key]); c.Parameters.AddWithValue("@e", par.Value.EdoCtaId);
                                if (Convert.ToInt32(c.ExecuteScalar()) > 0 && (!desde.HasValue || par.Key.Fecha.Date < desde.Value)) desde = par.Key.Fecha.Date;
                            }
                        }
                    if (desde.HasValue) saldos.Add(Recalcular(cn, tx, cuenta, desde.Value, lote, "Carga", true));
                    }
                }
                catch
                {
                    // el error que importa es el original: un fallo al deshacer (conexion caida) no lo tapa
                    try { tx.Rollback(); } catch { }
                    throw;
                }
                try { tx.Commit(); }
                catch (Exception ex)
                {
                    // Si el Commit falla puede ser que SQL Server SI lo haya guardado (se cayo la conexion al contestar): no se asume que no quedo nada.
                    throw new InvalidOperationException("No se pudo confirmar la carga y no se sabe si quedó guardada. Verifica con «Deshacer última» o en el historial antes de volver a cargar este archivo. (" + ex.Message + ")", ex);
                }
            }
            return new ResultadoCarga { Lote = lote, Cargados = n, Omitidos = omitidos, Saldos = saldos };
        }

        private static string Corto(string s, int max) { s = s ?? ""; return s.Length <= max ? s : s.Substring(0, max); }

        // Da de baja (como lo hace Comercial: DeletedOn) los renglones del ultimo lote del usuario que siguen sin movimiento ligado. Los renglones que el
        // lote reajusto (saldo corrido) vuelven a su Balance anterior si nadie los cambio; si algo no se pudo devolver, o quedo algun renglon ligado, se recalcula
        // la cuenta desde la fecha mas antigua del lote.
        public string DeshacerUltima()
        {
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    Guid lote; string archivo;
                    using (var c = Cmd(cn, "SELECT TOP 1 Lote, ISNULL(Archivo,'') FROM zzBrosEdoCtaCarga WHERE UserID=@u AND Deshecho=0 ORDER BY ID DESC", tx))
                    {
                        c.Parameters.AddWithValue("@u", _usuario);
                        using (var r = c.ExecuteReader()) { if (!r.Read()) { r.Close(); tx.Rollback(); return "No hay cargas tuyas que deshacer."; } lote = r.GetGuid(0); archivo = r.GetString(1); }
                    }
                    // las cuentas que toca el lote (con la fecha mas antigua de lo que se va a quitar), y su candado
                    var fechas = new Dictionary<long, DateTime>();
                    using (var c = Cmd(cn, @"SELECT e.FinancialEntityID, MIN(e.DateAffectation) FROM docEdoCtaBanco e JOIN zzBrosEdoCtaCarga l ON l.EdoCtaID=e.EdoCtaID
WHERE l.Lote=@l AND l.Deshecho=0 AND e.DeletedOn IS NULL AND ISNULL(e.FinancialOperationID,0)=0 GROUP BY e.FinancialEntityID", tx))
                    {
                        c.Parameters.AddWithValue("@l", lote);
                        using (var r = c.ExecuteReader()) while (r.Read()) fechas[Id(r, 0)] = r.GetDateTime(1).Date;
                    }
                    foreach (var cta in fechas.Keys.OrderBy(x => x)) TomarCandadoDeCuenta(cn, tx, cta);
                    int bajas, ligados;
                    using (var c = Cmd(cn, @"SET NOCOUNT ON; UPDATE e SET DeletedOn=GETDATE(), DeletedBy=@u FROM docEdoCtaBanco e JOIN zzBrosEdoCtaCarga l ON l.EdoCtaID=e.EdoCtaID
WHERE l.Lote=@l AND l.Deshecho=0 AND e.DeletedOn IS NULL AND ISNULL(e.FinancialOperationID,0)=0; SELECT @@ROWCOUNT;", tx))
                    { c.Parameters.AddWithValue("@u", _usuario); c.Parameters.AddWithValue("@l", lote); bajas = Convert.ToInt32(c.ExecuteScalar()); }
                    using (var c = Cmd(cn, "SET NOCOUNT ON; SELECT COUNT(*) FROM docEdoCtaBanco e JOIN zzBrosEdoCtaCarga l ON l.EdoCtaID=e.EdoCtaID WHERE l.Lote=@l AND e.DeletedOn IS NULL", tx))
                    { c.Parameters.AddWithValue("@l", lote); ligados = Convert.ToInt32(c.ExecuteScalar()); }
                    using (var c = Cmd(cn, "SET NOCOUNT ON; UPDATE zzBrosEdoCtaCarga SET Deshecho=1 WHERE Lote=@l AND EdoCtaID IN (SELECT EdoCtaID FROM docEdoCtaBanco WHERE DeletedOn IS NOT NULL)", tx))
                    { c.Parameters.AddWithValue("@l", lote); c.ExecuteNonQuery(); }
                    int restaurados, sinRestaurar;
                    RestaurarBalances(cn, tx, lote, out restaurados, out sinRestaurar, fechas);
                    if (sinRestaurar > 0 || ligados > 0) RecalcularCuentas(cn, tx, fechas, Guid.NewGuid(), "Deshacer carga");
                    tx.Commit();
                    return "Se dieron de baja " + bajas + " renglones de «" + archivo + "»." + (ligados > 0 ? " " + ligados + " ya están ligados a un movimiento bancario y se dejaron." : "") +
                        (restaurados > 0 ? " Se devolvió el saldo de " + restaurados + " renglones." : "") +
                        (sinRestaurar > 0 ? " " + sinRestaurar + " renglones tenían un saldo cambiado después y no se devolvieron: se recalculó el saldo de la cuenta." : "");
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // ---------- duplicados que YA estaban en el estado de cuenta ----------
        // Renglones vigentes desde una fecha, de todas las cuentas (o de una). Los lee tal cual estan en Comercial, venga de donde venga la carga.
        public List<RenglonEdoCta> Renglones(DateTime desde, long? cuenta = null)
        {
            using (var cn = Abrir()) return LeerRenglones(cn, null, desde, cuenta);
        }

        private static List<RenglonEdoCta> LeerRenglones(SqlConnection cn, SqlTransaction tx, DateTime desde, long? cuenta)
        {
            var lista = new List<RenglonEdoCta>();
            using (var c = Cmd(cn, @"SELECT e.EdoCtaID, e.FinancialEntityID, ISNULL(f.FinancialEntityName,''), e.DateAffectation, ISNULL(e.Debit,0), ISNULL(e.Credit,0),
 CASE WHEN k.ID IS NULL THEN e.Balance ELSE k.SaldoDespues END,   -- saldo del BANCO si lo cargo Bancos (el Balance nativo puede ser calculado); si no, el Balance
 ISNULL(CONVERT(nvarchar(300), e.Description),''), CASE WHEN ISNULL(e.FinancialOperationID,0)<>0 THEN 1 ELSE 0 END, e.CreatedOn
FROM docEdoCtaBanco e LEFT JOIN orgFinancialEntity f ON f.FinancialEntityID = e.FinancialEntityID
OUTER APPLY (SELECT TOP 1 x.ID, x.SaldoDespues FROM zzBrosEdoCtaCarga x WHERE x.EdoCtaID = e.EdoCtaID AND x.Deshecho = 0 ORDER BY x.ID DESC) k
WHERE e.DeletedOn IS NULL AND e.DateAffectation >= @d AND (@c IS NULL OR e.FinancialEntityID = @c)", tx))
            {
                c.Parameters.AddWithValue("@d", desde.Date);
                c.Parameters.AddWithValue("@c", cuenta.HasValue ? (object)cuenta.Value : DBNull.Value);
                using (var r = c.ExecuteReader())
                    while (r.Read())
                        lista.Add(new RenglonEdoCta
                        {
                            EdoCtaId = Id(r, 0), CuentaId = Id(r, 1), Cuenta = r.GetString(2), Fecha = r.GetDateTime(3).Date, Cargo = Dinero(r.GetValue(4)), Abono = Dinero(r.GetValue(5)),
                            Saldo = r.IsDBNull(6) ? (decimal?)null : Dinero(r.GetValue(6)), Descripcion = r.GetString(7), Ligado = Ent(r, 8) == 1, Cargado = r.IsDBNull(9) ? (DateTime?)null : r.GetDateTime(9)
                        });
            }
            return lista;
        }

        public List<GrupoDuplicado> DuplicadosExistentes(DateTime desde, long? cuenta = null) { List<string> omitidas; return DuplicadosExistentes(desde, cuenta, out omitidas); }

        // cuentasOmitidas: cuentas cuyo saldo es el del dia (no por movimiento): no se pueden revisar sin arriesgar movimientos legitimos.
        public List<GrupoDuplicado> DuplicadosExistentes(DateTime desde, long? cuenta, out List<string> cuentasOmitidas) { return RevisionDuplicados.Buscar(Renglones(desde, cuenta), out cuentasOmitidas); }

        // Da de baja (como lo hace Comercial: DeletedOn/DeletedBy, nunca DELETE) los renglones indicados, SOLO si siguen vigentes, SIN pago ligado y
        // SIGUEN siendo copias sobrantes con el estado de cuenta de AHORA (la lista pudo verse hace rato: si alguien ya borro o ligo la copia que se
        // conservaba, no se da de baja nada de ese movimiento). Antes guarda una copia completa de cada renglon en zzBrosEdoCtaBaja para restaurarlos.
        public string DarDeBajaDuplicados(IEnumerable<long> ids)
        {
            var pedidos = ids.Distinct().ToList();
            if (pedidos.Count == 0) return "No hay renglones que dar de baja.";
            var lote = Guid.NewGuid(); int bajas = 0;
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    // 1) revalidar contra el estado de cuenta tal como esta ahora, con la misma regla de la deteccion
                    string todos = string.Join(",", pedidos.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));   // enteros: sin riesgo de inyeccion
                    DateTime minFecha;
                    using (var c = Cmd(cn, "SELECT MIN(DateAffectation) FROM docEdoCtaBanco WHERE EdoCtaID IN (" + todos + ")", tx))
                    { var o = c.ExecuteScalar(); if (o == null || o == DBNull.Value) { tx.Rollback(); return "Esos renglones ya no existen."; } minFecha = Convert.ToDateTime(o).Date; }
                    var vigentes = RevisionDuplicados.Buscar(LeerRenglones(cn, tx, minFecha.AddDays(-60), null));      // 60 dias antes: evidencia de si la cuenta trae saldo por movimiento
                    var validos = new HashSet<long>(vigentes.SelectMany(g => g.Sobrantes).Select(x => x.EdoCtaId));
                    var aBajar = pedidos.Where(validos.Contains).ToList();
                    if (aBajar.Count == 0) { tx.Rollback(); return "No se dio de baja nada: esos renglones ya cambiaron en el estado de cuenta (se revisó de nuevo y ya no son copias sobrantes)."; }

                    // 2) la hora exacta de la baja se guarda para restaurar solo lo que sigue como lo dejamos
                    DateTime ahora;
                    using (var c = Cmd(cn, "SELECT CONVERT(datetime2(6), GETDATE())", tx)) ahora = (DateTime)c.ExecuteScalar();
                    for (int i = 0; i < aBajar.Count; i += 500)
                    {
                        string lista = string.Join(",", aBajar.Skip(i).Take(500).Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)));
                        using (var c = Cmd(cn, @"SET NOCOUNT ON; INSERT INTO zzBrosEdoCtaBaja (Lote, UserID, EdoCtaID, FinancialEntityID, DateAffectation, Debit, Credit, Balance, Description, Reference, CreatedOn, Motivo, BajaOn, DeletedByAntes)
SELECT @l, @u, e.EdoCtaID, e.FinancialEntityID, e.DateAffectation, e.Debit, e.Credit, e.Balance, CONVERT(nvarchar(max), e.Description), e.Reference, e.CreatedOn, N'renglon repetido', @t, e.DeletedBy
FROM docEdoCtaBanco e WHERE e.EdoCtaID IN (" + lista + ") AND e.DeletedOn IS NULL AND ISNULL(e.FinancialOperationID,0)=0", tx))
                        { c.Parameters.AddWithValue("@l", lote); c.Parameters.AddWithValue("@u", _usuario); c.Parameters.Add("@t", SqlDbType.DateTime2).Value = ahora; c.ExecuteNonQuery(); }
                        using (var c = Cmd(cn, @"SET NOCOUNT ON; UPDATE docEdoCtaBanco SET DeletedOn=@t, DeletedBy=@u
WHERE EdoCtaID IN (" + lista + @") AND DeletedOn IS NULL AND ISNULL(FinancialOperationID,0)=0; SELECT @@ROWCOUNT;", tx))
                        { c.Parameters.AddWithValue("@u", _usuario); c.Parameters.Add("@t", SqlDbType.DateTime2).Value = ahora; bajas += Convert.ToInt32(c.ExecuteScalar()); }
                    }
                    // DeletedOn puede tener menos precision que la hora de arriba (datetime2(2) en Comercial): se guarda lo que QUEDO escrito, para poder compararlo despues
                    using (var c = Cmd(cn, "SET NOCOUNT ON; UPDATE b SET BajaOn = e.DeletedOn FROM zzBrosEdoCtaBaja b JOIN docEdoCtaBanco e ON e.EdoCtaID = b.EdoCtaID WHERE b.Lote=@l AND e.DeletedBy=@u", tx))
                    { c.Parameters.AddWithValue("@l", lote); c.Parameters.AddWithValue("@u", _usuario); c.ExecuteNonQuery(); }
                    // al quitar copias el saldo corrido de lo posterior cambia: se recalcula cada cuenta desde la fecha mas antigua que se toco
                    RecalcularCuentas(cn, tx, FechasDeBaja(cn, tx, lote), lote, "Baja de repetidos");
                    tx.Commit();
                }
                catch { tx.Rollback(); throw; }
            }
            int omitidos = pedidos.Count - bajas;
            return "Se dieron de baja " + bajas + " renglones repetidos." + (omitidos > 0 ? " " + omitidos + " no se tocaron (ya no estaban vigentes, ya tienen un movimiento ligado o dejaron de ser copias sobrantes)." : "");
        }

        // Por cuenta, la fecha mas antigua de los renglones de una baja de repetidos.
        private static Dictionary<long, DateTime> FechasDeBaja(SqlConnection cn, SqlTransaction tx, Guid lote)
        {
            var fechas = new Dictionary<long, DateTime>();
            using (var c = Cmd(cn, "SELECT FinancialEntityID, MIN(DateAffectation) FROM zzBrosEdoCtaBaja WHERE Lote=@l AND FinancialEntityID IS NOT NULL AND DateAffectation IS NOT NULL GROUP BY FinancialEntityID", tx))
            {
                c.Parameters.AddWithValue("@l", lote);
                using (var r = c.ExecuteReader()) while (r.Read()) fechas[Id(r, 0)] = r.GetDateTime(1).Date;
            }
            return fechas;
        }

        // Devuelve a vigentes los renglones de la ultima baja de duplicados de este usuario.
        public string RestaurarUltimaBaja()
        {
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    Guid lote;
                    using (var c = Cmd(cn, "SELECT TOP 1 Lote FROM zzBrosEdoCtaBaja WHERE UserID=@u AND Restaurado=0 ORDER BY ID DESC", tx))
                    {
                        c.Parameters.AddWithValue("@u", _usuario);
                        var o = c.ExecuteScalar();
                        if (o == null) { tx.Rollback(); return "No hay bajas tuyas que restaurar."; }
                        lote = (Guid)o;
                    }
                    // Solo se restaura lo que sigue exactamente como lo dejo la baja (misma hora y mismo usuario): si alguien lo borro despues
                    // a mano en Comercial, se respeta. Se devuelve el DeletedBy que tenia antes. (Bajas viejas sin BajaOn: basta que lo haya dado de baja este usuario.)
                    int n, total;
                    using (var c = Cmd(cn, "SELECT COUNT(*) FROM zzBrosEdoCtaBaja WHERE Lote=@l", tx)) { c.Parameters.AddWithValue("@l", lote); total = Convert.ToInt32(c.ExecuteScalar()); }
                    using (var c = Cmd(cn, @"SET NOCOUNT ON; UPDATE e SET DeletedOn=NULL, DeletedBy=b.DeletedByAntes FROM docEdoCtaBanco e JOIN zzBrosEdoCtaBaja b ON b.EdoCtaID=e.EdoCtaID
WHERE b.Lote=@l AND b.Restaurado=0 AND e.DeletedOn IS NOT NULL AND e.DeletedBy=b.UserID AND (b.BajaOn IS NULL OR e.DeletedOn=b.BajaOn); SELECT @@ROWCOUNT;", tx))
                    { c.Parameters.AddWithValue("@l", lote); n = Convert.ToInt32(c.ExecuteScalar()); }
                    using (var c = Cmd(cn, "SET NOCOUNT ON; UPDATE zzBrosEdoCtaBaja SET Restaurado=1 WHERE Lote=@l", tx)) { c.Parameters.AddWithValue("@l", lote); c.ExecuteNonQuery(); }
                    RecalcularCuentas(cn, tx, FechasDeBaja(cn, tx, lote), Guid.NewGuid(), "Restaurar repetidos");
                    tx.Commit();
                    return "Se restauraron " + n + " renglones." + (total > n ? " " + (total - n) + " no se restauraron porque alguien los cambió después en Comercial." : "");
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // ---------- saldo corrido ----------
        // Comercial NO calcula el saldo del estado de cuenta: su lista muestra docEdoCtaBanco.Balance tal cual. Aqui el Balance de cada renglon es el
        // saldo CORRIDO (saldo anterior + abono - cargo, en el orden dia / posicion / numero de renglon); el saldo que dio el banco queda aparte, en
        // zzBrosEdoCtaCarga.SaldoDespues, como punto de control. En tarjetas de credito el saldo del banco es deuda (sube con los cargos): el Balance
        // queda con el signo del calculo (la deuda sale negativa) y para comparar con el banco se le cambia el signo.
        public const string MotivoManual = "Recálculo manual";

        private static int TipoDeCuenta(SqlConnection cn, SqlTransaction tx, long cuenta)
        {
            using (var c = Cmd(cn, "SELECT FinancialEntityTypeID FROM orgFinancialEntity WHERE FinancialEntityID=@c", tx))
            { c.Parameters.AddWithValue("@c", cuenta); var o = c.ExecuteScalar(); return o == null || o is DBNull ? 1 : Convert.ToInt32(o); }
        }

        // Renglones vigentes de la cuenta desde una fecha, ya en el orden del saldo corrido.
        private static List<RenglonSaldo> LeerParaSaldo(SqlConnection cn, SqlTransaction tx, long cuenta, DateTime desde, int tipo)
        {
            var lista = new List<RenglonSaldo>();
            using (var c = Cmd(cn, @"SELECT e.EdoCtaID, e.DateAffectation, ISNULL(e.Debit,0), ISNULL(e.Credit,0), e.Balance, k.Posicion, k.SaldoDespues, k.SaldoDeuda
FROM docEdoCtaBanco e OUTER APPLY (SELECT TOP 1 x.Posicion, x.SaldoDespues, x.SaldoDeuda FROM zzBrosEdoCtaCarga x WHERE x.EdoCtaID = e.EdoCtaID AND x.Deshecho = 0 ORDER BY x.ID DESC) k
WHERE e.FinancialEntityID=@c AND e.DeletedOn IS NULL AND e.DateAffectation >= @d", tx))
            {
                c.CommandTimeout = 120;
                c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@d", desde.Date);
                using (var r = c.ExecuteReader())
                    while (r.Read())
                    {
                        bool deuda = r.IsDBNull(7) ? tipo == 2 : (bool)r.GetValue(7);
                        decimal? banco = r.IsDBNull(6) ? (decimal?)null : Math.Round(Convert.ToDecimal(r.GetValue(6)), 2) * (deuda ? -1m : 1m);
                        lista.Add(new RenglonSaldo
                        {
                            EdoCtaId = Id(r, 0), Fecha = r.GetDateTime(1).Date, Cargo = Dinero(r.GetValue(2)), Abono = Dinero(r.GetValue(3)),
                            Balance = r.IsDBNull(4) ? (decimal?)null : Dinero(r.GetValue(4)), Posicion = r.IsDBNull(5) ? (int?)null : Convert.ToInt32(r.GetValue(5)), SaldoBanco = banco
                        });
                    }
            }
            return SaldoCalculo.Ordenar(lista);
        }

        // El ultimo renglon vigente ANTES de una fecha que ya trae un saldo calculado (Balance distinto de cero: un Balance en blanco o en cero es un renglon que
        // nunca se calculo). Los renglones que haya despues de el y antes de la fecha no son confiables: el recalculo los incluye.
        private class AnclaComercial { public long EdoCtaId; public decimal Balance; public DateTime Fecha; }

        private static AnclaComercial UltimoSaldoCalculado(SqlConnection cn, SqlTransaction tx, long cuenta, DateTime antesDe)
        {
            using (var c = Cmd(cn, @"SELECT TOP 1 e.EdoCtaID, e.Balance, e.DateAffectation FROM docEdoCtaBanco e
OUTER APPLY (SELECT TOP 1 x.Posicion FROM zzBrosEdoCtaCarga x WHERE x.EdoCtaID = e.EdoCtaID AND x.Deshecho = 0 ORDER BY x.ID DESC) k
WHERE e.FinancialEntityID=@c AND e.DeletedOn IS NULL AND e.DateAffectation < @d AND e.Balance IS NOT NULL AND e.Balance <> 0
ORDER BY e.DateAffectation DESC, ISNULL(k.Posicion, 2147483647) DESC, e.EdoCtaID DESC", tx))
            {
                c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@d", antesDe.Date);
                using (var r = c.ExecuteReader())
                {
                    if (!r.Read()) return null;
                    return new AnclaComercial { EdoCtaId = Id(r, 0), Balance = Dinero(r.GetValue(1)), Fecha = r.GetDateTime(2).Date };
                }
            }
        }

        // Los renglones que van despues del ancla (en el orden de la cuenta), desde su dia.
        private static List<RenglonSaldo> DespuesDelAncla(SqlConnection cn, SqlTransaction tx, long cuenta, AnclaComercial ancla, int tipo)
        {
            var todos = LeerParaSaldo(cn, tx, cuenta, ancla.Fecha, tipo);
            int i = todos.FindIndex(x => x.EdoCtaId == ancla.EdoCtaId);
            return i < 0 ? todos : todos.Skip(i + 1).ToList();
        }

        // El saldo inicial capturado a mano con la fecha mas reciente que no pase de la indicada.
        private static bool SaldoCapturado(SqlConnection cn, SqlTransaction tx, long cuenta, DateTime hasta, out DateTime fecha, out decimal saldo)
        {
            fecha = DateTime.MinValue; saldo = 0m;
            using (var c = Cmd(cn, "SELECT TOP 1 Fecha, Saldo FROM zzBrosSaldoInicial WHERE FinancialEntityID=@c AND Fecha <= @d ORDER BY Fecha DESC, Id DESC", tx))
            {
                c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@d", hasta.Date);
                using (var r = c.ExecuteReader()) { if (!r.Read()) return false; fecha = r.GetDateTime(0).Date; saldo = Convert.ToDecimal(r.GetValue(1)); return true; }
            }
        }

        // Lo que se sabe del saldo de la cuenta justo antes de una fecha (para la vista previa de un archivo).
        public SaldosConocidos SaldosIniciales(long cuenta, DateTime fecha)
        {
            var s = new SaldosConocidos();
            using (var cn = Abrir())
            {
                var ancla = UltimoSaldoCalculado(cn, null, cuenta, fecha);
                if (ancla != null)
                {
                    // lo que Comercial tiene al empezar ese dia: el ultimo saldo calculado mas lo que movieron los renglones que van despues de el y antes de la fecha
                    decimal saldo = ancla.Balance;
                    foreach (var r in DespuesDelAncla(cn, null, cuenta, ancla, TipoDeCuenta(cn, null, cuenta)).Where(x => x.Fecha < fecha.Date)) saldo += r.Abono - r.Cargo;
                    s.Comercial = Math.Round(saldo, 2); s.ComercialFecha = ancla.Fecha;
                }
                DateTime cf; decimal cs;
                if (SaldoCapturado(cn, null, cuenta, fecha, out cf, out cs)) { s.Capturado = cs; s.CapturadoFecha = cf; }
            }
            return s;
        }

        // La persona captura el saldo con que empieza la cuenta (cuando no hay de donde sacarlo): saldo al empezar el dia indicado.
        public void GuardarSaldoInicial(long cuenta, DateTime fecha, decimal saldo)
        {
            using (var cn = Abrir())
            using (var c = Cmd(cn, "INSERT INTO zzBrosSaldoInicial (FinancialEntityID, OwnedBusinessEntityID, Fecha, Saldo, UserID) VALUES (@c, @o, @f, @s, @u)"))
            {
                c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@o", (long)_empresa); c.Parameters.AddWithValue("@f", fecha.Date);
                c.Parameters.Add("@s", SqlDbType.Decimal).Value = Math.Round(saldo, 2); c.Parameters.AddWithValue("@u", _usuario); c.ExecuteNonQuery();
            }
        }

        // Para el boton «Recalcular saldo…»: lo que pasaria, sin tocar nada.
        public ResultadoSaldo PrevisualizarRecalculo(long cuenta, DateTime desde)
        {
            using (var cn = Abrir()) return Recalcular(cn, null, cuenta, desde, Guid.Empty, MotivoManual, false);
        }

        // Recalculo manual: lote propio (se puede deshacer con DeshacerRecalculo), con el candado de la cuenta.
        public ResultadoSaldo RecalcularSaldo(long cuenta, DateTime desde, string motivo = null)
        {
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    TomarCandadoDeCuenta(cn, tx, cuenta);
                    var res = Recalcular(cn, tx, cuenta, desde, Guid.NewGuid(), string.IsNullOrEmpty(motivo) ? MotivoManual : motivo, true);
                    tx.Commit();
                    return res;
                }
                catch { try { tx.Rollback(); } catch { } throw; }
            }
        }

        // Recalculo dentro de la transaccion de quien llama (la carga, deshacer, bajas de repetidos). Cada renglon que cambia queda en zzBrosSaldoAjuste con el lote.
        public ResultadoSaldo RecalcularSaldo(long cuenta, DateTime desde, Guid lote, string motivo, SqlTransaction tx)
        {
            return Recalcular(tx.Connection, tx, cuenta, desde, lote, motivo, true);
        }

        // Saldo inicial del recorrido, por prioridad: 1) Balance del ultimo renglon anterior (ya calculado); 2) el primer renglon del rango que trae saldo
        // del banco (saldo - lo que movio); 3) el saldo inicial capturado (si es anterior al rango, el recorrido arranca en su fecha); 4) cero, y se avisa.
        private ResultadoSaldo Recalcular(SqlConnection cn, SqlTransaction tx, long cuenta, DateTime desde, Guid lote, string motivo, bool aplicar)
        {
            desde = desde.Date;
            int tipo = TipoDeCuenta(cn, tx, cuenta);
            var res = new ResultadoSaldo { Cuenta = cuenta, Lote = lote, Desde = desde };
            var previo = UltimoSaldoCalculado(cn, tx, cuenta, desde);
            // si entre ese ultimo saldo calculado y la fecha hay renglones sin calcular (cargados antes de esta version, o metidos a mano), tambien se recalculan
            var orden = previo != null ? DespuesDelAncla(cn, tx, cuenta, previo, tipo) : LeerParaSaldo(cn, tx, cuenta, desde, tipo);
            if (previo != null && orden.Count > 0 && orden[0].Fecha < desde) { desde = orden[0].Fecha; res.Desde = desde; }
            decimal ancla;
            if (previo != null) { ancla = previo.Balance; res.Origen = "último saldo en Comercial " + previo.Fecha.ToString("dd/MM/yyyy"); }
            else
            {
                var banco = SaldoCalculo.AnclaDesdeBanco(orden);
                if (banco.HasValue) { ancla = banco.Value; res.Origen = "saldo del banco"; }
                else
                {
                    DateTime fCap; decimal sCap;
                    if (SaldoCapturado(cn, tx, cuenta, desde, out fCap, out sCap))
                    {
                        ancla = sCap; res.Origen = "saldo inicial capturado " + fCap.ToString("dd/MM/yyyy");
                        if (fCap < desde) { desde = fCap; res.Desde = fCap; orden = LeerParaSaldo(cn, tx, cuenta, desde, tipo); }
                    }
                    else { ancla = 0m; res.Origen = "sin saldo inicial"; res.SinSaldoInicial = true; }
                }
            }
            var ajustes = SaldoCalculo.Recorrer(orden, ancla, res);
            if (aplicar && ajustes.Count > 0)
            {
                using (var u = Cmd(cn, @"SET NOCOUNT ON; UPDATE docEdoCtaBanco SET Balance=@n WHERE EdoCtaID=@e;
INSERT INTO zzBrosSaldoAjuste (Lote, EdoCtaID, BalanceAntes, BalanceNuevo, UserID, Motivo) VALUES (@l, @e, @a, @n, @u, @m)", tx))
                {
                    var pn = u.Parameters.Add("@n", SqlDbType.Float); var pe = u.Parameters.Add("@e", SqlDbType.BigInt); var pa = u.Parameters.Add("@a", SqlDbType.Float);
                    u.Parameters.AddWithValue("@l", lote); u.Parameters.AddWithValue("@u", _usuario); u.Parameters.AddWithValue("@m", Corto(motivo, 100));
                    foreach (var a in ajustes)
                    {
                        pn.Value = (double)a.Nuevo; pe.Value = a.EdoCtaId; pa.Value = a.Antes.HasValue ? (object)(double)a.Antes.Value : DBNull.Value;
                        u.ExecuteNonQuery();
                    }
                }
            }
            res.Aplicado = aplicar;
            return res;
        }

        // Devuelve a los renglones de un lote el Balance que tenian (los renglones que el propio lote inserto no cuentan: no tenian saldo antes), SOLO donde sigue igual a lo que dejo el recalculo (si alguien lo cambio despues, no se toca).
        // Devuelve cuantos se restauraron y cuantos no, y por cuenta la fecha mas antigua que toco el lote.
        private static void RestaurarBalances(SqlConnection cn, SqlTransaction tx, Guid lote, out int restaurados, out int sinRestaurar, Dictionary<long, DateTime> fechaPorCuenta)
        {
            using (var c = Cmd(cn, @"SELECT e.FinancialEntityID, MIN(e.DateAffectation) FROM zzBrosSaldoAjuste a JOIN docEdoCtaBanco e ON e.EdoCtaID = a.EdoCtaID
WHERE a.Lote=@l AND a.Revertido=0 AND e.DeletedOn IS NULL AND NOT EXISTS (SELECT 1 FROM zzBrosEdoCtaCarga z WHERE z.EdoCtaID = a.EdoCtaID AND z.Lote = a.Lote) GROUP BY e.FinancialEntityID", tx))
            {
                c.Parameters.AddWithValue("@l", lote);
                using (var r = c.ExecuteReader())
                    while (r.Read())
                    {
                        long cta = Id(r, 0); DateTime f = r.GetDateTime(1).Date;
                        DateTime ya; if (!fechaPorCuenta.TryGetValue(cta, out ya) || f < ya) fechaPorCuenta[cta] = f;
                    }
            }
            int vivos;
            using (var c = Cmd(cn, "SELECT COUNT(*) FROM zzBrosSaldoAjuste a JOIN docEdoCtaBanco e ON e.EdoCtaID = a.EdoCtaID WHERE a.Lote=@l AND a.Revertido=0 AND e.DeletedOn IS NULL AND NOT EXISTS (SELECT 1 FROM zzBrosEdoCtaCarga z WHERE z.EdoCtaID = a.EdoCtaID AND z.Lote = a.Lote)", tx))
            { c.Parameters.AddWithValue("@l", lote); vivos = Convert.ToInt32(c.ExecuteScalar()); }
            using (var c = Cmd(cn, @"SET NOCOUNT ON; UPDATE e SET Balance = a.BalanceAntes FROM docEdoCtaBanco e JOIN zzBrosSaldoAjuste a ON a.EdoCtaID = e.EdoCtaID
WHERE a.Lote=@l AND a.Revertido=0 AND e.DeletedOn IS NULL AND NOT EXISTS (SELECT 1 FROM zzBrosEdoCtaCarga z WHERE z.EdoCtaID = a.EdoCtaID AND z.Lote = a.Lote) AND ABS(ISNULL(e.Balance,0) - ISNULL(a.BalanceNuevo,0)) < 0.005; SELECT @@ROWCOUNT;", tx))
            { c.Parameters.AddWithValue("@l", lote); restaurados = Convert.ToInt32(c.ExecuteScalar()); }
            sinRestaurar = Math.Max(0, vivos - restaurados);
            using (var c = Cmd(cn, "SET NOCOUNT ON; UPDATE zzBrosSaldoAjuste SET Revertido=1 WHERE Lote=@l", tx)) { c.Parameters.AddWithValue("@l", lote); c.ExecuteNonQuery(); }
        }

        // Deshace el ultimo recalculo manual de este usuario: cada renglon vuelve a su Balance anterior si nadie lo cambio despues.
        public string DeshacerRecalculo()
        {
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    Guid lote;
                    using (var c = Cmd(cn, "SELECT TOP 1 Lote FROM zzBrosSaldoAjuste WHERE UserID=@u AND Revertido=0 AND Motivo=@m ORDER BY Id DESC", tx))
                    {
                        c.Parameters.AddWithValue("@u", _usuario); c.Parameters.AddWithValue("@m", MotivoManual);
                        var o = c.ExecuteScalar();
                        if (o == null) { tx.Rollback(); return "No hay recálculos tuyos que deshacer."; }
                        lote = (Guid)o;
                    }
                    var cuentas = new List<long>();
                    using (var c = Cmd(cn, "SELECT DISTINCT e.FinancialEntityID FROM zzBrosSaldoAjuste a JOIN docEdoCtaBanco e ON e.EdoCtaID=a.EdoCtaID WHERE a.Lote=@l ORDER BY 1", tx))
                    { c.Parameters.AddWithValue("@l", lote); using (var r = c.ExecuteReader()) while (r.Read()) cuentas.Add(Id(r, 0)); }
                    foreach (var cta in cuentas) TomarCandadoDeCuenta(cn, tx, cta);
                    int ok, no;
                    RestaurarBalances(cn, tx, lote, out ok, out no, new Dictionary<long, DateTime>());
                    tx.Commit();
                    return "Se restauró el saldo de " + ok + " renglones." + (no > 0 ? " " + no + " no se tocaron porque alguien los cambió después." : "");
                }
                catch { tx.Rollback(); throw; }
            }
        }

        // Despues de dar de baja o devolver renglones: recalcula cada cuenta desde la fecha mas antigua que se toco, en la misma transaccion.
        private void RecalcularCuentas(SqlConnection cn, SqlTransaction tx, Dictionary<long, DateTime> fechaPorCuenta, Guid lote, string motivo)
        {
            foreach (var kv in fechaPorCuenta.OrderBy(x => x.Key))
            {
                TomarCandadoDeCuenta(cn, tx, kv.Key);
                Recalcular(cn, tx, kv.Key, kv.Value, lote, motivo, true);
            }
        }

        // ---------- continuidad del saldo ----------
        // Lo ultimo que Comercial tiene de la cuenta ANTES de una fecha (el ultimo dia con saldo estrictamente anterior), mas los saldos del propio dia
        // de la fecha por si el archivo empieza a media jornada. null = la cuenta no tiene nada antes: es la primera carga y no hay con que comparar.
        public SaldoPrevio SaldoAnterior(long cuenta, DateTime fecha)
        {
            // El saldo que se compara es el del BANCO (zzBrosEdoCtaCarga.SaldoDespues) cuando el renglon lo cargo Bancos y lo trae; si no, el Balance calculado
            // (cambiado de signo en tarjetas, donde el banco da la deuda).
            const string saldo = @"CASE WHEN k.SaldoDespues IS NOT NULL THEN k.SaldoDespues
 WHEN ISNULL(k.SaldoDeuda, CASE WHEN f.FinancialEntityTypeID = 2 THEN 1 ELSE 0 END) = 1 THEN -e.Balance ELSE e.Balance END";
            const string desde = @"FROM docEdoCtaBanco e LEFT JOIN orgFinancialEntity f ON f.FinancialEntityID = e.FinancialEntityID
OUTER APPLY (SELECT TOP 1 x.Posicion, x.SaldoDespues, x.SaldoDeuda FROM zzBrosEdoCtaCarga x WHERE x.EdoCtaID = e.EdoCtaID AND x.Deshecho = 0 ORDER BY x.ID DESC) k";
            const string conSaldo = "(k.SaldoDespues IS NOT NULL OR ISNULL(e.Balance,0) <> 0)";
            using (var cn = Abrir())
            {
                DateTime dia;
                using (var c = Cmd(cn, "SELECT TOP 1 e.DateAffectation " + desde + " WHERE e.FinancialEntityID=@c AND e.DeletedOn IS NULL AND e.DateAffectation < @f AND " + conSaldo + " ORDER BY e.DateAffectation DESC"))
                {
                    c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@f", fecha.Date);
                    var o = c.ExecuteScalar(); if (o == null) return null;
                    dia = Convert.ToDateTime(o).Date;
                }
                var sp = new SaldoPrevio { Fecha = dia };
                long ultimoId = -1; int ultimaPos = -1;
                using (var c = Cmd(cn, "SELECT e.EdoCtaID, " + saldo + ", e.DateAffectation, ISNULL(k.Posicion, 2147483647) " + desde + @"
WHERE e.FinancialEntityID=@c AND e.DeletedOn IS NULL AND " + conSaldo + @"
  AND ((e.DateAffectation >= @d AND e.DateAffectation < @d1) OR (e.DateAffectation >= @f AND e.DateAffectation < @f1))"))
                {
                    c.Parameters.AddWithValue("@c", cuenta); c.Parameters.AddWithValue("@d", dia); c.Parameters.AddWithValue("@d1", dia.AddDays(1));
                    c.Parameters.AddWithValue("@f", fecha.Date); c.Parameters.AddWithValue("@f1", fecha.Date.AddDays(1));
                    using (var r = c.ExecuteReader())
                        while (r.Read())
                        {
                            if (r.IsDBNull(1)) continue;
                            decimal s = Dinero(r.GetValue(1)); long id = Id(r, 0); int pos = Convert.ToInt32(r.GetValue(3));
                            if (!sp.Saldos.Contains(s)) sp.Saldos.Add(s);
                            if (r.GetDateTime(2).Date == dia && (pos > ultimaPos || (pos == ultimaPos && id > ultimoId))) { ultimaPos = pos; ultimoId = id; sp.Ultimo = s; }
                        }
                }
                return sp.Saldos.Count == 0 ? null : sp;
            }
        }

        // ---------- otro cargador activo ----------
        // Renglones recientes que NO cargo BrosLMV Bancos pero que traen la marca de otra herramienta de carga (TransactionSyncFyID: la usa SmartConnect).
        // Si la base no tiene esa columna, no hay nada que decir.
        public List<OtroCargador> OtrosCargadores(int dias)
        {
            var lista = new List<OtroCargador>();
            using (var cn = Abrir())
            {
                using (var c = Cmd(cn, "SELECT COL_LENGTH('docEdoCtaBanco','TransactionSyncFyID')"))
                { var o = c.ExecuteScalar(); if (o == null || o == DBNull.Value) return lista; }
                using (var c = Cmd(cn, @"SELECT CONVERT(nvarchar(100), e.TransactionSyncFyID), COUNT(*), MIN(e.CreatedOn), MAX(e.CreatedOn)
FROM docEdoCtaBanco e
WHERE e.CreatedOn >= @d AND e.DeletedOn IS NULL AND ISNULL(CONVERT(nvarchar(100), e.TransactionSyncFyID),'') <> ''
  AND NOT EXISTS (SELECT 1 FROM zzBrosEdoCtaCarga l WHERE l.EdoCtaID = e.EdoCtaID)
GROUP BY CONVERT(nvarchar(100), e.TransactionSyncFyID) ORDER BY MAX(e.CreatedOn) DESC"))
                {
                    c.Parameters.AddWithValue("@d", DateTime.Today.AddDays(-Math.Max(1, dias)));
                    using (var r = c.ExecuteReader())
                        while (r.Read())
                            lista.Add(new OtroCargador { Nombre = r.GetString(0), Renglones = Ent(r, 1), Desde = r.GetDateTime(2), Hasta = r.GetDateTime(3) });
                }
            }
            return lista;
        }

        // ---------- layouts de la empresa (versionados) ----------
        public List<Layout> LayoutsEmpresa()
        {
            var lista = new List<Layout>();
            using (var cn = Abrir())
            using (var c = Cmd(cn, "SELECT Json FROM zzBrosBancoLayout WHERE Activo=1 ORDER BY Id"))
            using (var r = c.ExecuteReader())
                while (r.Read()) { try { lista.Add(Layout.DeDatos(r.GetString(0))); } catch { } }
            return lista;
        }

        // Guarda una version nueva (la anterior queda en el historial) y devuelve el numero de version.
        public int GuardarLayout(Layout l)
        {
            using (var cn = Abrir())
            using (var tx = cn.BeginTransaction())
            {
                try
                {
                    int v;
                    using (var c = Cmd(cn, "SELECT ISNULL(MAX(Version),0)+1 FROM zzBrosBancoLayout WHERE Id=@i", tx)) { c.Parameters.AddWithValue("@i", l.Id); v = Convert.ToInt32(c.ExecuteScalar()); }
                    l.Version = v; l.Origen = "empresa";
                    using (var c = Cmd(cn, "UPDATE zzBrosBancoLayout SET Activo=0 WHERE Id=@i", tx)) { c.Parameters.AddWithValue("@i", l.Id); c.ExecuteNonQuery(); }
                    using (var c = Cmd(cn, "INSERT INTO zzBrosBancoLayout (Id, Version, Json, UserID, Activo) VALUES (@i,@v,@j,@u,1)", tx))
                    { c.Parameters.AddWithValue("@i", l.Id); c.Parameters.AddWithValue("@v", v); c.Parameters.AddWithValue("@j", l.ADatos()); c.Parameters.AddWithValue("@u", _usuario); c.ExecuteNonQuery(); }
                    tx.Commit();
                    return v;
                }
                catch { tx.Rollback(); throw; }
            }
        }

        public List<Layout> HistorialDeLayout(string id)
        {
            var lista = new List<Layout>();
            using (var cn = Abrir())
            using (var c = Cmd(cn, "SELECT Json FROM zzBrosBancoLayout WHERE Id=@i ORDER BY Version DESC"))
            {
                c.Parameters.AddWithValue("@i", id);
                using (var r = c.ExecuteReader()) while (r.Read()) { try { lista.Add(Layout.DeDatos(r.GetString(0))); } catch { } }
            }
            return lista;
        }

        // Quita el ajuste de la empresa: vuelve a usarse el layout de fabrica (el historial se conserva).
        public void QuitarLayout(string id)
        {
            using (var cn = Abrir())
            using (var c = Cmd(cn, "UPDATE zzBrosBancoLayout SET Activo=0 WHERE Id=@i"))
            { c.Parameters.AddWithValue("@i", id); c.ExecuteNonQuery(); }
        }

        // Volver a una version anterior = guardarla como version nueva (el historial nunca se pierde).
        public int RestaurarLayout(string id, int version)
        {
            var l = HistorialDeLayout(id).FirstOrDefault(x => x.Version == version);
            if (l == null) throw new InvalidOperationException("No existe la version " + version + " del layout " + id + ".");
            return GuardarLayout(l);
        }

        // ---------- usuarios de Comercial ----------
        public class Usuario { public int Id; public string Nombre = ""; public bool Administrador; public override string ToString() { return Nombre; } }

        public List<Usuario> Usuarios()
        {
            var lista = new List<Usuario>();
            using (var cn = Abrir())
            using (var c = Cmd(cn, "SELECT UserID, ISNULL(UserName,''), ISNULL(UserGroupID,0) FROM engUser WHERE DeletedOn IS NULL ORDER BY UserName"))
            using (var r = c.ExecuteReader())
                while (r.Read()) lista.Add(new Usuario { Id = Convert.ToInt32(r.GetValue(0)), Nombre = r.GetString(1), Administrador = Convert.ToInt32(r.GetValue(2)) == 1 });
            return lista;
        }

        public bool EsAdministrador(int usuario)
        {
            return Usuarios().Any(u => u.Id == usuario && u.Administrador);
        }

        // Quien puede crear o cambiar layouts: todos (predeterminado), solo administradores o usuarios elegidos.
        public bool PuedeEditarLayouts(int usuario)
        {
            string modo = Config("layouts.permiso", "todos");
            if (modo == "admin") return EsAdministrador(usuario);
            if (modo == "usuarios")
                return EsAdministrador(usuario) || Config("layouts.usuarios", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Any(x => x.Trim() == usuario.ToString());
            return true;
        }

        // ---------- configuracion de la empresa ----------
        public string Config(string clave, string predeterminado = "")
        {
            using (var cn = Abrir())
            using (var c = Cmd(cn, "SELECT Valor FROM zzBrosBancoConfig WHERE Clave=@k"))
            { c.Parameters.AddWithValue("@k", clave); var o = c.ExecuteScalar(); return o == null || o is DBNull ? predeterminado : Convert.ToString(o); }
        }

        public void PonerConfig(string clave, string valor)
        {
            using (var cn = Abrir())
            using (var c = Cmd(cn, "MERGE zzBrosBancoConfig AS t USING (SELECT @k AS Clave) s ON t.Clave=s.Clave WHEN MATCHED THEN UPDATE SET Valor=@v WHEN NOT MATCHED THEN INSERT (Clave,Valor) VALUES (@k,@v);"))
            { c.Parameters.AddWithValue("@k", clave); c.Parameters.AddWithValue("@v", (object)valor ?? DBNull.Value); c.ExecuteNonQuery(); }
        }
    }
}
