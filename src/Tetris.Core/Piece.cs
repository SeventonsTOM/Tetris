namespace Tetris.Core;

public enum Tetromino { I = 1, O, T, S, Z, J, L }
public readonly record struct Cell(int X, int Y);
public readonly record struct Piece(Tetromino Kind, int Rotation, int X, int Y)
{
    internal const int CellCount = 4;
    private static readonly Cell[][] Layouts =
    [
        [new(0, 1), new(1, 1), new(2, 1), new(3, 1)], // I
        [new(1, 0), new(2, 0), new(1, 1), new(2, 1)], // O
        [new(1, 0), new(0, 1), new(1, 1), new(2, 1)], // T
        [new(1, 0), new(2, 0), new(0, 1), new(1, 1)], // S
        [new(0, 0), new(1, 0), new(1, 1), new(2, 1)], // Z
        [new(0, 0), new(0, 1), new(1, 1), new(2, 1)], // J
        [new(2, 0), new(0, 1), new(1, 1), new(2, 1)]  // L
    ];

    public Cell[] Cells()
    {
        var cells = new Cell[CellCount];
        CopyCells(cells);
        return cells;
    }

    internal void CopyCells(Span<Cell> cells)
    {
        if (Kind < Tetromino.I || Kind > Tetromino.L) throw new ArgumentOutOfRangeException(nameof(Kind));
        var layout = Layouts[(int)Kind - 1];
        int size = Kind == Tetromino.I ? 4 : 3;
        int rotation = Kind == Tetromino.O ? 0 : Rotation & 3;
        for (int i = 0; i < CellCount; i++)
        {
            var c = layout[i];
            for (int r = 0; r < rotation; r++) c = new(size - 1 - c.Y, c.X);
            cells[i] = new(c.X + X, c.Y + Y);
        }
    }
}
