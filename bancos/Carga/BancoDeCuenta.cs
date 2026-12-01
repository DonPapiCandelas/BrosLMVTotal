// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System.Linq;
using System.Text.RegularExpressions;
using BrosLMV.Bancos.Motor;

namespace BrosLMV.Bancos.Carga
{
    // Verifica que el banco del archivo sea el de la cuenta donde se va a cargar. El banco de la cuenta sale del campo «Banco» de la cuenta en
    // Comercial (orgFinancialEntity.BankName) y, si viene vacio, del nombre de la cuenta. Si no se puede saber, no se opina (null).
    public static class BancoDeCuenta
    {
        // Clave, como se muestra y los nombres con que se conoce (ya sin acentos ni mayusculas). Banamex/Citibanamex y BBVA/Bancomer son el mismo banco.
        private static readonly string[][] Conocidos =
        {
            new[] { "banamex", "Banamex", "banamex", "citibanamex", "citi banamex", "banco nacional de mexico" },
            new[] { "bbva", "BBVA", "bbva", "bancomer", "bbva bancomer" },
            new[] { "hsbc", "HSBC", "hsbc" },
            new[] { "santander", "Santander", "santander" },
            new[] { "banorte", "Banorte", "banorte", "ixe" },
            new[] { "inbursa", "Inbursa", "inbursa" },
            new[] { "scotiabank", "Scotiabank", "scotiabank", "scotia" },
            new[] { "banbajio", "BanBajío", "banbajio", "bajio" },
            new[] { "azteca", "Azteca", "azteca", "banco azteca" },
            new[] { "bancoppel", "BanCoppel", "bancoppel" },
            new[] { "afirme", "Afirme", "afirme" },
            new[] { "monex", "Monex", "monex" },
            new[] { "mifel", "Mifel", "mifel" },
            new[] { "banregio", "Banregio", "banregio" },
            new[] { "multiva", "Multiva", "multiva" },
            new[] { "mercadopago", "Mercado Pago", "mercado pago" },
            new[] { "uala", "Ualá", "uala" },
            new[] { "stp", "STP", "stp" },
            new[] { "fondeadora", "Fondeadora", "fondeadora" },
        };

        private static string[] Buscar(string texto)
        {
            string t = BancoTexto.Norm(texto ?? "");
            if (t.Length == 0) return null;
            foreach (var b in Conocidos)
                for (int i = 2; i < b.Length; i++)
                    if (Regex.IsMatch(t, @"(^|[^a-z0-9])" + Regex.Escape(b[i]) + @"($|[^a-z0-9])")) return b;
            return null;
        }

        // Nombre «bonito» del banco si es de los conocidos; si no, el texto tal cual.
        public static string Nombre(string banco)
        {
            var b = Buscar(banco);
            return b != null ? b[1] : (banco ?? "").Trim();
        }

        // El banco de la cuenta, para mostrarlo: lo que dice Comercial o, si no, lo que se deduce del nombre. Vacio = no se sabe.
        public static string BancoDe(CuentaBanco c)
        {
            if (c == null) return "";
            var b = Buscar(c.Banco) ?? Buscar(c.Nombre);
            if (b != null) return b[1];
            return (c.Banco ?? "").Trim();
        }

        // true: es el mismo banco; false: es otro; null: no se puede saber (falta el banco del archivo o el de la cuenta).
        public static bool? Coincide(string bancoArchivo, CuentaBanco cuenta)
        {
            if (cuenta == null || string.IsNullOrWhiteSpace(bancoArchivo)) return null;
            var delArchivo = Buscar(bancoArchivo);
            var delaCuenta = Buscar(cuenta.Banco) ?? Buscar(cuenta.Nombre);
            if (delaCuenta != null)
            {
                if (delArchivo != null) return delArchivo[0] == delaCuenta[0];
                // el banco del archivo no es de los conocidos: se compara el texto contra el de la cuenta
                string nb = BancoTexto.Norm(bancoArchivo);
                return BancoTexto.Norm(cuenta.Banco + " " + cuenta.Nombre).Contains(nb);
            }
            // la cuenta no dice un banco conocido: solo se afirma si el texto del banco del archivo aparece en la cuenta
            string n = BancoTexto.Norm(bancoArchivo);
            string cb = BancoTexto.Norm(cuenta.Banco);
            if (cb.Length > 0 && (cb.Contains(n) || n.Contains(cb))) return true;
            if (BancoTexto.Norm(cuenta.Nombre).Contains(n)) return true;
            return null;
        }

        // «El archivo es de Banamex y la cuenta elegida es de BBVA. Elige la cuenta correcta.»; vacio = no hay conflicto (o no se puede saber).
        public static string Aviso(string bancoArchivo, CuentaBanco cuenta)
        {
            if (Coincide(bancoArchivo, cuenta) != false) return "";
            string delaCuenta = BancoDe(cuenta);
            return "El archivo es de " + Nombre(bancoArchivo) + " y la cuenta elegida es de " + (delaCuenta.Length > 0 ? delaCuenta : cuenta.Nombre) + ". Elige la cuenta correcta.";
        }
    }
}
