// BrosLMV - Botones personalizados para CONTPAQi Comercial PRO
// Copyright (C) 2026 Cristofer Candelas Garcia
// GPL-3.0-or-later. Ver LICENSE en la raiz del repositorio.

using System.Linq;
using BrosLMV.Bancos.Motor;

namespace BrosLMV.Bancos.Carga
{
    public enum NivelVeredicto { Neutro, Verde, Ambar, Rojo }

    // Lo unico que la persona necesita saber de un archivo antes de cargarlo, en una sola frase. La franja del detalle y la etiqueta de la lista salen de aqui.
    public enum AccionVeredicto { Ninguna, ConfirmarCuenta, CargarAsi, CasillaCargarSinComprobar, CasillaCargarAunqueNoCuadre, CasillaCuentaCorrecta }

    public class VeredictoArchivo
    {
        public NivelVeredicto Nivel;
        public string Chip = "";                 // etiqueta corta para la lista
        public string Frase = "";                // la frase de la franja: que paso y que hacer
        public AccionVeredicto Accion;           // lo que la persona puede hacer ahi mismo (casilla o boton)
        public bool Marcada;                     // la casilla ya esta marcada

        private static VeredictoArchivo V(NivelVeredicto n, string chip, string frase, AccionVeredicto accion = AccionVeredicto.Ninguna, bool marcada = false)
        {
            return new VeredictoArchivo { Nivel = n, Chip = chip, Frase = frase, Accion = accion, Marcada = marcada };
        }

        public static VeredictoArchivo De(AnalisisArchivo a)
        {
            var v = Base(a);
            // Cargar en la cuenta de otro banco, confirmado a proposito: se sigue viendo la casilla (para poder desmarcarla) y nunca sale en verde.
            if (a.AvisoBanco.Length > 0 && a.BancoDistintoConfirmado && v.Accion == AccionVeredicto.Ninguna && a.Estado != EstadoArchivo.YaCargado && a.Estado != EstadoArchivo.SinLayout && a.Estado != EstadoArchivo.Error)
            {
                v.Accion = AccionVeredicto.CasillaCuentaCorrecta; v.Marcada = true;
                if (v.Nivel == NivelVeredicto.Verde) v.Nivel = NivelVeredicto.Ambar;
            }
            return v;
        }

        private static VeredictoArchivo Base(AnalisisArchivo a)
        {
            var cmp = a.Comprobante;
            if (a.Estado == EstadoArchivo.SinLayout)
                return V(NivelVeredicto.Rojo, "Sin layout", "No reconozco este archivo. Ábrelo en Layouts para enseñarme a leerlo." + (a.Mensaje.Length > 0 ? " " + a.Mensaje : ""));
            if (a.Estado == EstadoArchivo.Error)
                return V(NivelVeredicto.Rojo, a.Chip.Length > 0 ? a.Chip : "No se pudo leer", a.Mensaje.Length > 0 ? a.Mensaje : "No se pudo leer el archivo.");
            if (a.Estado == EstadoArchivo.YaCargado)
                return V(NivelVeredicto.Neutro, a.Chip, a.Mensaje.Length > 0 ? a.Mensaje : "Todos los movimientos de este archivo ya están en Comercial. No hay nada que cargar.");
            if (a.Estado == EstadoArchivo.Revisar && a.Chip == "Leyendo…")
                return V(NivelVeredicto.Neutro, a.Chip, "Leyendo el archivo…");
            if (a.Grupos.Any(g => g.Cuenta == null))
                return V(NivelVeredicto.Ambar, a.Chip, a.Grupos.Count > 1 ? "Elige la cuenta de cada grupo en «Cargar en»." : "Elige la cuenta donde se van a cargar los movimientos en «Cargar en».");
            if (a.AvisoBanco.Length > 0 && !a.BancoDistintoConfirmado)
                return V(NivelVeredicto.Rojo, "Banco distinto", a.AvisoBanco, AccionVeredicto.CasillaCuentaCorrecta, false);
            if (a.Estado == EstadoArchivo.NoCuadra)
                return V(NivelVeredicto.Rojo, "No cuadra", "No cuadra: " + a.Incompleto + " No se carga.", AccionVeredicto.CasillaCargarAunqueNoCuadre, false);

            bool sinVerificar = cmp != null && cmp.Estado == ComprobanteEstado.SinVerificar;
            string conf = cmp != null && cmp.Confirmaciones.Count > 0 ? cmp.Confirmaciones[0] + " " : "";
            string motivo = cmp != null && cmp.Motivos.Count > 0 ? cmp.Motivos[0] : "No hay con qué comprobar que se leyó todo. Revisa el detalle contra el original antes de cargar.";
            if (a.Estado == EstadoArchivo.SinVerificar)
                return V(NivelVeredicto.Ambar, "Sin verificar", conf + motivo + " Marca «Cargar sin comprobar» para cargarlo así.", AccionVeredicto.CasillaCargarSinComprobar, false);

            if (a.Estado == EstadoArchivo.Revisar)
            {
                if (a.Chip == "Confirma la cuenta")
                {
                    string sug = a.Grupos.Select(g => g.Sugerencia.Motivo).FirstOrDefault(m => !string.IsNullOrEmpty(m));
                    return V(NivelVeredicto.Ambar, a.Chip, "Confirma que esta es la cuenta correcta" + (sug != null ? " (se sugiere: " + sug + ")" : "") + ".", AccionVeredicto.ConfirmarCuenta);
                }
                if (a.Chip == "El saldo no continúa")
                    return V(NivelVeredicto.Ambar, a.Chip, a.Grupos.Select(g => g.AvisoContinuidad).FirstOrDefault(m => m.Length > 0) ?? "El saldo no continúa el último de la cuenta.", AccionVeredicto.CargarAsi);
                if (a.Chip == "El saldo no cuadra")
                    return V(NivelVeredicto.Rojo, a.Chip, "El saldo corrido no cuadra en " + a.Resultado.RupturasSaldo + (a.Resultado.RupturasSaldo == 1 ? " renglón" : " renglones") + ": falta algún movimiento, el archivo está incompleto o se mezclaron cuentas. No se carga.");
                if (a.Chip == "Tope de 500 movimientos")
                    return V(NivelVeredicto.Ambar, a.Chip, "El archivo trae 500 movimientos, que es el tope: puede estar cortado. Pide el periodo por partes. No se carga.");
                return V(NivelVeredicto.Ambar, a.Chip, a.Mensaje.Length > 0 ? a.Mensaje : "Revisa el archivo antes de cargar.");
            }

            // Listo
            int n = a.TotalNuevos;
            string cargar = " Listo para cargar " + n.ToString("#,##0") + (n == 1 ? " movimiento." : " movimientos.");
            if (a.Incompleto.Length > 0)
                return V(NivelVeredicto.Ambar, "No cuadra · se cargará", "No cuadra, pero lo vas a cargar así: " + a.Incompleto, AccionVeredicto.CasillaCargarAunqueNoCuadre, true);
            if (sinVerificar)
                return V(NivelVeredicto.Ambar, "Sin comprobar · se cargará", "Se cargará sin comprobar, como lo pediste. " + motivo, AccionVeredicto.CasillaCargarSinComprobar, true);
            if (conf.Length == 0 && cmp != null && cmp.Cadena == CadenaSaldo.Verificada) conf = "El saldo corrido cuadra. ";
            if (conf.Length == 0) conf = "Se leyó sin problemas. ";
            return V(NivelVeredicto.Verde, "Listo", conf + cargar.TrimStart());
        }
    }
}
