// CoordinateInput.cs — (x,y,z) 座標入力のパース (UnityEngine に依存しない)
// 入力形式: (3,2,5) / 3,2,5 / 3 2 5。全角の（）と，、全角数字・全角空白にも対応。
// 座標の意味: x=筋 1〜9、y=高さ 1〜9、z=段 1〜9。Y=0 は使わない。
// 返す座標はすべて 1〜9 のユーザー座標。盤内部座標 (0〜8) への変換は呼び出し側で行う。
//   内部 x = x - 1、内部 y(段) = z - 1、高さ = y
using System;
using System.Collections.Generic;

public struct UserCoord
{
    public int x; // 筋 1〜9
    public int y; // 高さ 1〜9
    public int z; // 段 1〜9
    public override string ToString() { return "(" + x + "," + y + "," + z + ")"; }
}

public static class CoordinateInput
{
    // 成功すれば true を返し、coord に値を入れる。失敗時は false (coord は未使用)。
    public static bool TryParse(string input, out UserCoord coord)
    {
        coord = new UserCoord();
        if (string.IsNullOrEmpty(input)) return false;

        // 全角文字を半角に正規化: （） ，、全角数字、全角空白、−(全角マイナス)
        var chars = new List<char>();
        foreach (char c in input)
        {
            if (c == '（' || c == '(') continue;              // 括弧は捨てる
            if (c == '）' || c == ')') continue;
            if (c == '，' || c == '、' || c == ',') { chars.Add(','); continue; }
            if (c == '　' || c == ' ') { chars.Add(' '); continue; }
            if (c == '－' || c == '−') { chars.Add('-'); continue; }
            if (c >= '０' && c <= '９') { chars.Add((char)('0' + (c - '０'))); continue; }
            chars.Add(c);
        }
        string s = new string(chars.ToArray()).Trim();
        if (s.Length == 0) return false;

        // カンマ区切りと空白区切りの両方に対応
        string[] parts = s.Split(new char[] { ',', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3) return false;

        int[] v = new int[3];
        for (int i = 0; i < 3; i++)
        {
            // 数字 (と先頭の -) 以外が混ざっていたら拒否
            string p = parts[i];
            if (p.Length == 0) return false;
            for (int j = 0; j < p.Length; j++)
            {
                char c = p[j];
                if (j == 0 && c == '-') continue;
                if (c < '0' || c > '9') return false;
            }
            if (!int.TryParse(p, out v[i])) return false;
            if (v[i] < 1 || v[i] > 9) return false; // 1〜9 のみ。0 や 10 は拒否
        }
        coord = new UserCoord { x = v[0], y = v[1], z = v[2] };
        return true;
    }

    // 入力が不正な場合の日本語エラーメッセージ (成功時は null)
    public static string ErrorMessage(string input)
    {
        UserCoord c;
        if (TryParse(input, out c)) return null;
        if (string.IsNullOrEmpty(input) || input.Trim().Length == 0)
            return "座標を入力してください (例: (5,1,3))";
        return "1〜9の数字で入力してください (例: (5,1,3))";
    }
}
