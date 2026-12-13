// ShogiLogic.cs — 真の3D将棋ロジック (9x9x9 = 729マス、UnityEngine に依存しない)
// 座標: 内部 x=0..8 (1筋..9筋), y=0..8 (高さ1..9、0が一番下), z=0..8 (1段..9段)
// ユーザー座標 (x,y,z): x=筋 1〜9、y=高さ 1〜9、z=段 1〜9。内部座標 = ユーザー座標 - 1。
// (5,1,7) と (5,2,7) は違うマス。同じ (x,z) でも y が違えば別マスに置ける。
// 先手(Sente=0)は z が減る方向 (f=-1) へ進む。後手(Gote=1)は z が増える方向 (f=+1)。
// ルール判定はすべて 3D で行う。Y は見た目の高さではなく、移動・王手・詰みの判定に使う本物の軸。
using System;
using System.Collections.Generic;

public enum PieceKind
{
    Empty = 0,
    Fu = 1,      // 歩
    Kyo = 2,     // 香
    Kei = 3,     // 桂
    Gin = 4,     // 銀
    Kin = 5,     // 金
    Kaku = 6,    // 角
    Hisha = 7,   // 飛
    King = 8,    // 玉/王
    Tokin = 9,   // と
    NariKyo = 10, // 成香
    NariKei = 11, // 成桂
    NariGin = 12, // 成銀
    Uma = 13,    // 馬 (成角)
    Ryu = 14     // 竜 (成飛)
}

public struct Piece
{
    public PieceKind kind;
    public int owner; // 0=先手, 1=後手, -1=空
    public static Piece EmptyPiece { get { return new Piece { kind = PieceKind.Empty, owner = -1 }; } }
    public bool IsEmpty { get { return kind == PieceKind.Empty; } }
}

public struct ShogiMove
{
    public int fromX, fromY, fromZ; // 打つ場合は -1
    public int toX, toY, toZ;
    public bool isDrop;
    public PieceKind dropKind; // 打つ駒 (成る前の種類)
    public bool promote;
    public PieceKind capturedKind; // 取った駒 (成る前の種類, Emptyなら無し)
    public bool IsValid { get { return toX >= 0 && toX < 9 && toY >= 0 && toY < 9 && toZ >= 0 && toZ < 9; } }
}

// 方向ベクトル (dx,dy,dz)。各成分は -1/0/1。
public struct Dir
{
    public int dx, dy, dz;
    public Dir(int dx, int dy, int dz) { this.dx = dx; this.dy = dy; this.dz = dz; }
}

public class ShogiLogic
{
    public const int Sente = 0;
    public const int Gote = 1;

    public Piece[,,] board = new Piece[9, 9, 9]; // [x,y,z]
    // hands[owner, baseKindIndex] baseKind: 0=Fu,1=Kyo,2=Kei,3=Gin,4=Kin,5=Kaku,6=Hisha
    public int[,] hands = new int[2, 7];
    public int turn = Sente;
    public int moveCount = 0;

    public ShogiLogic() { SetupInitial(); }

    public static int BaseIndex(PieceKind k)
    {
        switch (k)
        {
            case PieceKind.Fu: case PieceKind.Tokin: return 0;
            case PieceKind.Kyo: case PieceKind.NariKyo: return 1;
            case PieceKind.Kei: case PieceKind.NariKei: return 2;
            case PieceKind.Gin: case PieceKind.NariGin: return 3;
            case PieceKind.Kin: return 4;
            case PieceKind.Kaku: case PieceKind.Uma: return 5;
            case PieceKind.Hisha: case PieceKind.Ryu: return 6;
            default: return -1;
        }
    }

    public static PieceKind BaseKind(PieceKind k)
    {
        switch (k)
        {
            case PieceKind.Tokin: return PieceKind.Fu;
            case PieceKind.NariKyo: return PieceKind.Kyo;
            case PieceKind.NariKei: return PieceKind.Kei;
            case PieceKind.NariGin: return PieceKind.Gin;
            case PieceKind.Uma: return PieceKind.Kaku;
            case PieceKind.Ryu: return PieceKind.Hisha;
            default: return k;
        }
    }

    public static PieceKind PromotedKind(PieceKind k)
    {
        switch (k)
        {
            case PieceKind.Fu: return PieceKind.Tokin;
            case PieceKind.Kyo: return PieceKind.NariKyo;
            case PieceKind.Kei: return PieceKind.NariKei;
            case PieceKind.Gin: return PieceKind.NariGin;
            case PieceKind.Kaku: return PieceKind.Uma;
            case PieceKind.Hisha: return PieceKind.Ryu;
            default: return k;
        }
    }

    public static bool CanPromoteKind(PieceKind k)
    {
        return k == PieceKind.Fu || k == PieceKind.Kyo || k == PieceKind.Kei ||
               k == PieceKind.Gin || k == PieceKind.Kaku || k == PieceKind.Hisha;
    }

    public static bool IsPromoted(PieceKind k)
    {
        return k == PieceKind.Tokin || k == PieceKind.NariKyo || k == PieceKind.NariKei ||
               k == PieceKind.NariGin || k == PieceKind.Uma || k == PieceKind.Ryu;
    }

    // 表示用1〜2文字。成香/成桂/成銀は2文字、それ以外は1文字。
    public static string DisplayText(Piece p)
    {
        if (p.IsEmpty) return "";
        switch (p.kind)
        {
            case PieceKind.Fu: return "歩";
            case PieceKind.Kyo: return "香";
            case PieceKind.Kei: return "桂";
            case PieceKind.Gin: return "銀";
            case PieceKind.Kin: return "金";
            case PieceKind.Kaku: return "角";
            case PieceKind.Hisha: return "飛";
            case PieceKind.King: return p.owner == Sente ? "玉" : "王";
            case PieceKind.Tokin: return "と";
            case PieceKind.NariKyo: return "成香";
            case PieceKind.NariKei: return "成桂";
            case PieceKind.NariGin: return "成銀";
            case PieceKind.Uma: return "馬";
            case PieceKind.Ryu: return "竜";
            default: return "?";
        }
    }

    public static string KindName(PieceKind k)
    {
        switch (k)
        {
            case PieceKind.Fu: return "歩兵";
            case PieceKind.Kyo: return "香車";
            case PieceKind.Kei: return "桂馬";
            case PieceKind.Gin: return "銀将";
            case PieceKind.Kin: return "金将";
            case PieceKind.Kaku: return "角行";
            case PieceKind.Hisha: return "飛車";
            case PieceKind.King: return "玉将";
            default: return k.ToString();
        }
    }

    public void SetupInitial()
    {
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++) board[x, y, z] = Piece.EmptyPiece;
        for (int o = 0; o < 2; o++) for (int i = 0; i < 7; i++) hands[o, i] = 0;
        turn = Sente; moveCount = 0;
        // 初期配置は通常の将棋と同じ並びを y=1 の層 (内部 y=0、最下層) に置く。40枚すべて y=1 から開始。
        // 後手 (z=0..2)
        PieceKind[] back = { PieceKind.Kyo, PieceKind.Kei, PieceKind.Gin, PieceKind.Kin, PieceKind.King, PieceKind.Kin, PieceKind.Gin, PieceKind.Kei, PieceKind.Kyo };
        for (int x = 0; x < 9; x++) board[x, 0, 0] = new Piece { kind = back[x], owner = Gote };
        board[1, 0, 1] = new Piece { kind = PieceKind.Kaku, owner = Gote };
        board[7, 0, 1] = new Piece { kind = PieceKind.Hisha, owner = Gote };
        for (int x = 0; x < 9; x++) board[x, 0, 2] = new Piece { kind = PieceKind.Fu, owner = Gote };
        // 先手 (z=6..8)
        for (int x = 0; x < 9; x++) board[x, 0, 6] = new Piece { kind = PieceKind.Fu, owner = Sente };
        board[1, 0, 7] = new Piece { kind = PieceKind.Hisha, owner = Sente };
        board[7, 0, 7] = new Piece { kind = PieceKind.Kaku, owner = Sente };
        for (int x = 0; x < 9; x++) board[x, 0, 8] = new Piece { kind = back[x], owner = Sente };
    }

    public ShogiLogic Clone()
    {
        var c = new ShogiLogic();
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++) c.board[x, y, z] = board[x, y, z];
        for (int o = 0; o < 2; o++) for (int i = 0; i < 7; i++) c.hands[o, i] = hands[o, i];
        c.turn = turn; c.moveCount = moveCount;
        return c;
    }

    static bool InBoard(int x, int y, int z) { return x >= 0 && x < 9 && y >= 0 && y < 9 && z >= 0 && z < 9; }

    // 成りゾーン: z≦3 (先手) / z≧7 (後手)。y は関係なし。内部 z: 先手 0..2 / 後手 6..8。
    public bool InPromotionZone(int owner, int z)
    {
        return owner == Sente ? z <= 2 : z >= 6;
    }

    public bool CanPromote(ShogiMove m)
    {
        if (m.isDrop) return false;
        Piece p = board[m.fromX, m.fromY, m.fromZ];
        if (!CanPromoteKind(p.kind)) return false;
        return InPromotionZone(p.owner, m.fromZ) || InPromotionZone(p.owner, m.toZ);
    }

    public bool MustPromote(ShogiMove m)
    {
        if (m.isDrop) return false;
        Piece p = board[m.fromX, m.fromY, m.fromZ];
        int last = p.owner == Sente ? 0 : 8;
        int second = p.owner == Sente ? 1 : 7;
        if (p.kind == PieceKind.Fu || p.kind == PieceKind.Kyo) return m.toZ == last;
        if (p.kind == PieceKind.Kei) return m.toZ == last || m.toZ == second;
        return false;
    }

    // ---- 方向セット (先手基準。後手は dz の符号を反転して使う) ----
    // 1マス移動の方向
    static List<Dir> StepDirs(PieceKind kind, int owner)
    {
        int f = owner == Sente ? -1 : 1; // 前進方向 (dz)
        var list = new List<Dir>();
        switch (kind)
        {
            case PieceKind.King:
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                    if (dx != 0 || dy != 0 || dz != 0) list.Add(new Dir(dx, dy, dz));
                break;
            case PieceKind.Kin:
            case PieceKind.Tokin:
            case PieceKind.NariKyo:
            case PieceKind.NariKei:
            case PieceKind.NariGin:
                // 金: 後ろ斜め (dz=-f かつ dx≠0 または dy≠0) を除く全方向 = 18方向
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    if (dz == -f && (dx != 0 || dy != 0)) continue; // 後ろ斜めを除く
                    list.Add(new Dir(dx, dy, dz));
                }
                break;
            case PieceKind.Gin:
                // 銀: dz=f の9方向 + dz=-f かつ (dx,dy)≠(0,0) の8方向 = 17方向
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                {
                    list.Add(new Dir(dx, dy, f));
                    if (dx != 0 || dy != 0) list.Add(new Dir(dx, dy, -f));
                }
                break;
            case PieceKind.Fu:
                list.Add(new Dir(0, 0, f)); // 前に1マス
                list.Add(new Dir(0, 1, 0)); // 上に1マス
                break;
            case PieceKind.Uma:
                // 馬: 1マス直交6方向 (角のすべりは別)
                list.Add(new Dir(1, 0, 0)); list.Add(new Dir(-1, 0, 0));
                list.Add(new Dir(0, 1, 0)); list.Add(new Dir(0, -1, 0));
                list.Add(new Dir(0, 0, 1)); list.Add(new Dir(0, 0, -1));
                break;
            case PieceKind.Ryu:
                // 竜: 1マス斜め方向 (0でない成分が2つ以上の隣接セル = 20方向)
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    int nz = (dx != 0 ? 1 : 0) + (dy != 0 ? 1 : 0) + (dz != 0 ? 1 : 0);
                    if (nz >= 2) list.Add(new Dir(dx, dy, dz));
                }
                break;
        }
        return list;
    }

    // すべり移動の方向
    static List<Dir> SlideDirs(PieceKind kind, int owner)
    {
        int f = owner == Sente ? -1 : 1;
        var list = new List<Dir>();
        switch (kind)
        {
            case PieceKind.Hisha:
            case PieceKind.Ryu:
                // 飛: X・Y・Zいずれかの軸に沿って任意の距離 (3Dルーク)
                list.Add(new Dir(1, 0, 0)); list.Add(new Dir(-1, 0, 0));
                list.Add(new Dir(0, 1, 0)); list.Add(new Dir(0, -1, 0));
                list.Add(new Dir(0, 0, 1)); list.Add(new Dir(0, 0, -1));
                break;
            case PieceKind.Kaku:
            case PieceKind.Uma:
                // 角: 斜めに任意の距離。各成分 -1/0/1 で 0でない成分が2つ以上 = 20方向
                for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++) for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dy == 0 && dz == 0) continue;
                    int nz = (dx != 0 ? 1 : 0) + (dy != 0 ? 1 : 0) + (dz != 0 ? 1 : 0);
                    if (nz >= 2) list.Add(new Dir(dx, dy, dz));
                }
                break;
            case PieceKind.Kyo:
                // 香: 前にまっすぐ、または上にまっすぐ
                list.Add(new Dir(0, 0, f));
                list.Add(new Dir(0, 1, 0));
                break;
        }
        return list;
    }

    // 桂のジャンプ先 (相手の駒を飛び越える)
    static List<Dir> KnightJumps(int owner)
    {
        int f = owner == Sente ? -1 : 1;
        var list = new List<Dir>();
        list.Add(new Dir(1, 0, 2 * f));
        list.Add(new Dir(-1, 0, 2 * f));
        list.Add(new Dir(0, 1, 2 * f));
        list.Add(new Dir(0, -1, 2 * f));
        return list;
    }

    bool ClearLine(int fx, int fy, int fz, int tx, int ty, int tz)
    {
        int sx = Math.Sign(tx - fx), sy = Math.Sign(ty - fy), sz = Math.Sign(tz - fz);
        int x = fx + sx, y = fy + sy, z = fz + sz;
        while (x != tx || y != ty || z != tz)
        {
            if (!board[x, y, z].IsEmpty) return false;
            x += sx; y += sy; z += sz;
        }
        return true;
    }

    // ---- 攻撃判定 (玉への到達可能性。ピンなどは考慮しない純粋な動き判定) ----
    public bool IsSquareAttacked(int tx, int ty, int tz, int byOwner)
    {
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++)
        {
            Piece p = board[x, y, z];
            if (p.IsEmpty || p.owner != byOwner) continue;
            if (AttacksSquare(x, y, z, tx, ty, tz)) return true;
        }
        return false;
    }

    bool AttacksSquare(int fx, int fy, int fz, int tx, int ty, int tz)
    {
        Piece p = board[fx, fy, fz];
        int dx = tx - fx, dy = ty - fy, dz = tz - fz;
        if (dx == 0 && dy == 0 && dz == 0) return false;
        // 1マス移動で届くか
        foreach (var d in StepDirs(p.kind, p.owner))
            if (dx == d.dx && dy == d.dy && dz == d.dz) return true;
        // 桂のジャンプで届くか
        if (p.kind == PieceKind.Kei)
            foreach (var d in KnightJumps(p.owner))
                if (dx == d.dx && dy == d.dy && dz == d.dz) return true;
        // すべりで届くか
        foreach (var d in SlideDirs(p.kind, p.owner))
        {
            int k = 0;
            if (d.dx != 0) { if (dx % d.dx != 0) continue; k = dx / d.dx; }
            else if (dx != 0) continue;
            if (d.dy != 0) { if (dy % d.dy != 0) continue; int kk = dy / d.dy; if (k == 0) k = kk; else if (kk != k) continue; }
            else if (dy != 0) continue;
            if (d.dz != 0) { if (dz % d.dz != 0) continue; int kk = dz / d.dz; if (k == 0) k = kk; else if (kk != k) continue; }
            else if (dz != 0) continue;
            if (k >= 1 && ClearLine(fx, fy, fz, tx, ty, tz)) return true;
        }
        return false;
    }

    public bool IsInCheck(int owner)
    {
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++)
        {
            Piece p = board[x, y, z];
            if (!p.IsEmpty && p.kind == PieceKind.King && p.owner == owner)
                return IsSquareAttacked(x, y, z, 1 - owner);
        }
        return false; // 玉が無い異常系 (テスト用盤面など)
    }

    // ---- 擬合法手 (王手を無視した移動先) ----
    // promote=false/true の両方を列挙する。UI側で成り選択に使う。
    // includeKingCapture=false: 玉は取らない (詰みで終局するため)。
    List<ShogiMove> PseudoMovesFrom(int x, int y, int z)
    {
        var list = new List<ShogiMove>();
        Piece p = board[x, y, z];
        if (p.IsEmpty) return list;
        Action<int, int, int> tryStep = (tx, ty, tz) =>
        {
            if (!InBoard(tx, ty, tz)) return;
            Piece t = board[tx, ty, tz];
            if (!t.IsEmpty && t.owner == p.owner) return;
            if (!t.IsEmpty && t.kind == PieceKind.King) return; // 玉は取らない
            var m = new ShogiMove { fromX = x, fromY = y, fromZ = z, toX = tx, toY = ty, toZ = tz, isDrop = false, promote = false, capturedKind = t.IsEmpty ? PieceKind.Empty : BaseKind(t.kind) };
            if (CanPromote(m))
            {
                if (MustPromote(m)) { m.promote = true; list.Add(m); }
                else { list.Add(m); var m2 = m; m2.promote = true; list.Add(m2); }
            }
            else list.Add(m);
        };
        Action<int, int, int> trySlide = (dx, dy, dz) =>
        {
            int tx = x + dx, ty = y + dy, tz = z + dz;
            while (InBoard(tx, ty, tz))
            {
                Piece t = board[tx, ty, tz];
                if (!t.IsEmpty && t.owner == p.owner) break;
                if (!t.IsEmpty && t.kind == PieceKind.King) break; // 玉は取らない
                var m = new ShogiMove { fromX = x, fromY = y, fromZ = z, toX = tx, toY = ty, toZ = tz, isDrop = false, promote = false, capturedKind = t.IsEmpty ? PieceKind.Empty : BaseKind(t.kind) };
                if (CanPromote(m))
                {
                    if (MustPromote(m)) { m.promote = true; list.Add(m); }
                    else { list.Add(m); var m2 = m; m2.promote = true; list.Add(m2); }
                }
                else list.Add(m);
                if (!t.IsEmpty) break; // 取ったら止まる
                tx += dx; ty += dy; tz += dz;
            }
        };
        foreach (var d in StepDirs(p.kind, p.owner)) tryStep(x + d.dx, y + d.dy, z + d.dz);
        foreach (var d in SlideDirs(p.kind, p.owner)) trySlide(d.dx, d.dy, d.dz);
        if (p.kind == PieceKind.Kei)
            foreach (var d in KnightJumps(p.owner)) tryStep(x + d.dx, y + d.dy, z + d.dz);
        return list;
    }

    // ---- 合法手 (自玉が取られないものだけ) ----
    public List<ShogiMove> LegalMovesFrom(int x, int y, int z)
    {
        var result = new List<ShogiMove>();
        Piece p = board[x, y, z];
        if (p.IsEmpty || p.owner != turn) return result;
        foreach (var m in PseudoMovesFrom(x, y, z))
        {
            var c = Clone(); c.ApplyMoveUnchecked(m);
            if (!c.IsInCheck(p.owner)) result.Add(m);
        }
        return result;
    }

    // 打ち駒の合法手 (空いている (x,y,z) すべてが候補)
    public List<ShogiMove> LegalDrops(PieceKind dropKind)
    {
        var result = new List<ShogiMove>();
        int idx = BaseIndex(dropKind);
        if (idx < 0 || hands[turn, idx] <= 0) return result;
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++)
        {
            if (!board[x, y, z].IsEmpty) continue;
            if (!IsDropSquareLegal(dropKind, x, y, z)) continue;
            var m = new ShogiMove { fromX = -1, fromY = -1, fromZ = -1, toX = x, toY = y, toZ = z, isDrop = true, dropKind = dropKind, promote = false };
            var c = Clone(); c.ApplyMoveUnchecked(m);
            if (!c.IsInCheck(turn)) result.Add(m);
        }
        return result;
    }

    bool IsDropSquareLegal(PieceKind kind, int x, int y, int z)
    {
        // 行き場のない駒 (z のみで決まる。y は関係なし)
        // 先手: 歩・香は z=1 (内部 z=0)、桂は z=1,2 (内部 z=0,1)。後手は反転。
        if (kind == PieceKind.Fu || kind == PieceKind.Kyo)
        {
            if (turn == Sente && z == 0) return false;
            if (turn == Gote && z == 8) return false;
        }
        if (kind == PieceKind.Kei)
        {
            if (turn == Sente && z <= 1) return false;
            if (turn == Gote && z >= 7) return false;
        }
        // 二歩: 同じ x (筋) に自軍の不成の歩が1つでもあれば、その x には歩を打てない (y・z は問わない)
        if (kind == PieceKind.Fu)
        {
            for (int yy = 0; yy < 9; yy++) for (int zz = 0; zz < 9; zz++)
            {
                Piece p = board[x, yy, zz];
                if (!p.IsEmpty && p.owner == turn && p.kind == PieceKind.Fu) return false;
            }
        }
        return true;
    }

    public List<ShogiMove> AllLegalMoves(int owner)
    {
        int saved = turn; turn = owner;
        var all = new List<ShogiMove>();
        for (int x = 0; x < 9; x++) for (int y = 0; y < 9; y++) for (int z = 0; z < 9; z++)
            if (!board[x, y, z].IsEmpty && board[x, y, z].owner == owner)
                all.AddRange(LegalMovesFrom(x, y, z));
        PieceKind[] drops = { PieceKind.Fu, PieceKind.Kyo, PieceKind.Kei, PieceKind.Gin, PieceKind.Kin, PieceKind.Kaku, PieceKind.Hisha };
        foreach (var k in drops) all.AddRange(LegalDrops(k));
        turn = saved;
        return all;
    }

    public bool IsCheckmate(int owner)
    {
        return AllLegalMoves(owner).Count == 0;
    }

    // 手番の手として合法か (成り選択込みで完全一致を探す)
    public bool IsLegalMove(ShogiMove m)
    {
        foreach (var legal in AllLegalMoves(turn))
        {
            if (legal.fromX == m.fromX && legal.fromY == m.fromY && legal.fromZ == m.fromZ &&
                legal.toX == m.toX && legal.toY == m.toY && legal.toZ == m.toZ &&
                legal.isDrop == m.isDrop && legal.dropKind == m.dropKind && legal.promote == m.promote) return true;
        }
        return false;
    }

    public void ApplyMoveUnchecked(ShogiMove m)
    {
        if (m.isDrop)
        {
            int idx = BaseIndex(m.dropKind);
            hands[turn, idx]--;
            board[m.toX, m.toY, m.toZ] = new Piece { kind = m.dropKind, owner = turn };
        }
        else
        {
            Piece p = board[m.fromX, m.fromY, m.fromZ];
            Piece target = board[m.toX, m.toY, m.toZ];
            if (!target.IsEmpty)
            {
                int idx = BaseIndex(target.kind);
                if (idx >= 0) hands[turn, idx]++;
            }
            PieceKind k = p.kind;
            if (m.promote) k = PromotedKind(k);
            board[m.toX, m.toY, m.toZ] = new Piece { kind = k, owner = turn };
            board[m.fromX, m.fromY, m.fromZ] = Piece.EmptyPiece;
        }
        turn = 1 - turn;
        moveCount++;
    }

    // 合法手なら適用して true
    public bool ApplyMove(ShogiMove m)
    {
        if (!IsLegalMove(m)) return false;
        ApplyMoveUnchecked(m);
        return true;
    }
}
