using KotoList.Core.Domain;

namespace KotoList.ViewModels;

/// <summary>
/// 保存できなかった入力を、自動では保存しなかった（保存できない間に、同じ所がほかの端末や AI のアプリで変わっていたため）。
/// 入力は残っていて、詳細ペインで、どちらを使うか選べる。
/// </summary>
public sealed class UnsavedInputConflictException() : Exception("保存できなかった入力と同じ所が、ほかで変わっています。");

/// <summary>詳細ペインの入力欄 1 つの、保存の状態（入力中の文字は、持ち主の ViewModel が持つ）。</summary>
/// <remarks>
/// 受け取る文字は、どれも <paramref name="normalize"/> で保存するときの形にそろえてから比べる。呼ぶ側は、表示している文字をそのまま渡す
/// （前後の空白や改行の種類など、表示と保存で違ってよいものを、変更とみなさないため）。返す文字も、そろえた形になる。
/// </remarks>
/// <param name="value">データベースにある値。</param>
/// <param name="normalize">保存するときの形にそろえる（<see cref="InputText"/>）。</param>
internal sealed class SavedText(string? value, Func<string?, string> normalize)
{
    /// <summary>データベースにあると分かっている値。</summary>
    private string stored = normalize(value);

    /// <summary><see cref="stored"/> になった入力（保存するときに整えられて、<see cref="stored"/> と違うことがある）。</summary>
    private string settled = normalize(value);

    private int saving;

    /// <summary>最後に始めた保存が失敗したら、知らせずに済ませてよいか（<see cref="SaveAsync"/> の isQuiet）。</summary>
    private QuietState lastQuiet = new(false);

    /// <summary>最後に始めた保存。同じ欄の保存は 1 つずつ行う（自分の保存を、ほかの変更と見まちがえないため）。</summary>
    private Task last = Task.CompletedTask;

    /// <summary>保存に失敗した入力が残っているか。次に保存する前に、ほかで変わっていないかを確かめる。</summary>
    private bool failed;

    /// <summary>保存した値。保存している途中は、保存しようとしている値（同じものを 2 回保存しないため）。</summary>
    public string Saved { get; private set; } = normalize(value);

    /// <summary>入力を保存できない間に、ほかで変わった値。利用者が選ぶまで、入力は保存しない。無ければ null。</summary>
    public string? Conflict { get; private set; }

    /// <summary>まだ保存されていない入力があるか。保存している途中も含む（失敗するかもしれないため）。</summary>
    public bool HasInput(string text) => saving > 0 || Conflict is not null || Differs(text);

    /// <summary>表示している文字が、保存した値（保存している途中なら、その値）と違うか。</summary>
    public bool Differs(string text) => normalize(text) != Saved;

    /// <summary>保存する。失敗したら、まだ保存していないことにする（次に保存するときに、もう一度試す）。</summary>
    /// <param name="text">保存する値。</param>
    /// <param name="read">今の値を読む。対象が無くなっていたら null。</param>
    /// <param name="write">保存し、保存された値を返す。</param>
    /// <param name="isQuiet">
    /// 想定できる失敗を、例外にせずに済ませるか（打つのが止まったときの自動の保存。入力は残り、編集を終えたときにもう一度保存する）。
    /// 保存している間に、同じ文字の、知らせる保存を求められたら、そちらは何もせずに終わるので、代わりに例外にする。
    /// </param>
    /// <exception cref="UnsavedInputConflictException">前に失敗したあと、ほかで変わっていた。</exception>
    public async Task SaveAsync(string text, Func<Task<string?>> read, Func<Task<string>> write, bool isQuiet = false)
    {
        text = normalize(text);
        if (Conflict is not null || text == Saved)
        {
            lastQuiet.IsQuiet &= isQuiet;
            return;
        }

        var quiet = lastQuiet = new QuietState(isQuiet);
        Saved = text;
        saving++;
        var previous = last;
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        last = done.Task;
        try
        {
            await previous;
            if (Conflict is not null)
            {
                // 待っている間に、ほかで変わっていると分かった
                throw new UnsavedInputConflictException();
            }

            if (failed && await read() is { } value && normalize(value) is var current && current != stored && current != text)
            {
                Conflict = current;
                throw new UnsavedInputConflictException();
            }

            stored = normalize(await write());
            settled = text;
            failed = false;
        }
        catch (Exception ex)
        {
            OperationError.MarkAsInput(ex);
            failed = true;
            if (Saved == text)
            {
                Saved = settled;
            }

            if (quiet.IsQuiet && OperationError.Classify(ex) is not null)
            {
                return;
            }

            throw;
        }
        finally
        {
            if (--saving == 0)
            {
                // 続けて保存したうちの一部だけが失敗しても、最後に保存できた入力にそろえる
                Saved = settled;
            }

            done.SetResult();
        }
    }

    /// <summary>データベースの今の値を受け取る（同期のあと、開き直したとき）。入力していなければ、表示もその値にする。</summary>
    /// <param name="text">表示している値。</param>
    /// <param name="received">データベースの今の値。</param>
    /// <param name="allowsEmpty">空にして保存できるか。できないものは、空のまま編集を終えると、保存した値に戻る。</param>
    /// <returns>表示を変えるときは、その値。変えないときは null。</returns>
    public string? Receive(string text, string? received, bool allowsEmpty)
    {
        text = normalize(text);
        var current = normalize(received);
        if (saving > 0)
        {
            // 受け取った値は、保存する前のものかもしれない
            return null;
        }

        var isUntouched = Conflict is null && text == Saved;
        if (isUntouched || text == current || (!allowsEmpty && text.Length == 0))
        {
            Settle(current);

            // 同じ内容なら、表示は変えない（前後の空白や改行を打っている途中かもしれないため）
            return isUntouched && text != current ? current : null;
        }

        if (failed)
        {
            Conflict = current == stored ? null : current;
        }
        else
        {
            // 編集している途中。編集しているほうを残す（同期の形式 3.10）。元の文字に戻しても、受け取った値とは違うので保存する
            Saved = settled = stored = current;
        }

        return null;
    }

    /// <summary>まだ保存していない入力を、失敗したものとして扱う（続けて保存するはずだったものの手前で失敗したとき）。</summary>
    public void MarkFailed(string text) => failed |= HasInput(text);

    /// <summary>ほかで変わった値の代わりに、入力のほうを使うことにする（このあと保存する）。</summary>
    public void UseInput()
    {
        if (Conflict is { } current)
        {
            Settle(current);
        }
    }

    /// <summary>入力をやめて、ほかで変わった値を使う。</summary>
    /// <returns>表示する値。選ぶものが無ければ null。</returns>
    public string? UseStored()
    {
        var current = Conflict;
        UseInput();
        return current;
    }

    /// <summary>入力を空にして編集を終えたときに、代わりに表示する値（ほかで変わっていたら、変わったあとの今の値）。</summary>
    public string Revert() => UseStored() ?? Saved;

    private void Settle(string current)
    {
        Saved = settled = stored = current;
        Conflict = null;
        failed = false;
    }

    /// <summary>1 回の保存の、失敗を知らせずに済ませてよいか（保存している間に変わることがある）。</summary>
    private sealed class QuietState(bool isQuiet)
    {
        public bool IsQuiet { get; set; } = isQuiet;
    }
}
