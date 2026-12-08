namespace Tetris.Core;

public enum Tetromino { I = 1, O, T, S, Z, J, L }
public readonly record struct Cell(int X, int Y);
public readonly record struct Piece(Tetromino Kind, int Rotation, int X, int Y)
{
    public Cell[] Cells()
    {
        Cell[] cells = Kind switch
        {
            Tetromino.I => [new(0, 1), new(1, 1), new(2, 1), new(3, 1)],
            Tetromino.O => [new(1, 0), new(2, 0), new(1, 1), new(2, 1)],
            Tetromino.T => [new(1, 0), new(0, 1), new(1, 1), new(2, 1)],
            Tetromino.S => [new(1, 0), new(2, 0), new(0, 1), new(1, 1)],
            Tetromino.Z => [new(0, 0), new(1, 0), new(1, 1), new(2, 1)],
            Tetromino.J => [new(0, 0), new(0, 1), new(1, 1), new(2, 1)],
            Tetromino.L => [new(2, 0), new(0, 1), new(1, 1), new(2, 1)],
            _ => throw new ArgumentOutOfRangeException(nameof(Kind))
        };
        int size = Kind == Tetromino.I ? 4 : 3;
        int rotation = ((Rotation % 4) + 4) % 4;
        for (int i = 0; i < cells.Length; i++)
        {
            var c = cells[i];
            if (Kind != Tetromino.O)
                for (int r = 0; r < rotation; r++) c = new(size - 1 - c.Y, c.X);
            cells[i] = new(c.X + X, c.Y + Y);
        }
        return cells;
    }
}
