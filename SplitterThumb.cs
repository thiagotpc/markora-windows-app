using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace Markora;

/// <summary>
/// Componente mínimo usado como "thumb" de redimensionamento.
/// Ele existe para encapsular a troca de cursor (tamanho horizontal) e ser reutilizado
/// pelos splitters do painel de arquivos e do TOC.
/// </summary>
public sealed class SplitterThumb : Grid
{
    private static readonly InputCursor ResizeCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeWestEast);

    /// <summary>
    /// Ativa/desativa o cursor de redimensionamento enquanto o ponteiro está sobre o splitter.
    /// </summary>
    public void SetResizeCursor(bool active)
    {
        ProtectedCursor = active ? ResizeCursor : null;
    }
}
