namespace BrosLMV.DescargasUI.Controles
{
    // Página que acepta un destino interno al navegar a ella («ajustes:salud», «cargar:rechazados»). Navegar("pagina:parametro") lo entrega aquí.
    public interface INavegable
    {
        void Abrir(string parametro);
    }
}
