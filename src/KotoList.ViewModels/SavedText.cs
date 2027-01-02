namespace KotoList.ViewModels;

/// <summary>
/// 保存できなかった入力を、自動では保存しなかった（保存できない間に、同じ所がほかの端末や AI のアプリで変わっていたため）。
/// 入力は残っていて、詳細ペインで、どちらを使うか選べる。
/// </summary>
public sealed class UnsavedInputConflictException() : Exception("保存できなかった入力と同じ所が、ほかで変わっています。");

/// <summary>詳細ペインの入力欄 1 つの、保存の状態（入力中の文字は、持ち主の ViewModel が持つ）。</summary>
/// <param name="value">データベースにある値。</param>
internal sealed class SavedText(string value)
{
    /// <summary>データベースにあると分かっている値。</summary>
    private string stored = value;

    private int saving;

    /// <summary>保存に失敗した入力が残っているか。次に保存する前に、ほかで変わっていないかを確かめる。</summary>
    private bool failed;

    private TaskCompletionSource? idle;

    /// <summary>保存した値。保存している途中は、保存しようとしている値（同じものを 2 回保存しないため）。</summary>
    public string Saved { get; private set; } = value;

    /// <summary>入力を保存できない間に、ほかで変わった値。利用者が選ぶまで、入力は保存しない。無ければ null。</summary>
    public string? Conflict { get; private set; }

    /// <summary>保存している途中なら、終わると完了する（失敗しても例外にしない）。</summary>
    public Task WhenIdle => idle?.Task ?? Task.CompletedTask;

    /// <summary>まだ保存されていない入力があるか。保存している途中も含む（失敗するかもしれないため）。</summary>
    public bool HasInput(string text) => saving > 0 || Conflict is not null || text != Saved;

    /// <summary>保存する。失敗したら、まだ保存していないことにする（次に保存するときに、もう一度試す）。</summary>
    /// <param name="text">保存する値。</param>
    /// <param name="read">今の値を読む。対象が無くなっていたら null。</param>
    /// <param name="write">保存し、保存された値を返す。</param>
    /// <exception cref="UnsavedInputConflictException">前に失敗したあと、ほかで変わっていた。</exception>
    public async Task SaveAsync(string text, Func<Task<string?>> read, Func<Task<string>> write)
    {
        if (Conflict is not null || text == Saved)
        {
            return;
        }

        Saved = text;
        if (saving++ == 0)
        {
            idle = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        try
        {
            if (failed && await read() is { } current && current != stored && current != text)
            {
                Conflict = current;
                throw new UnsavedInputConflictException();
            }

            stored = await write();
            failed = false;
        }
        catch
        {
            failed = true;
            if (Saved == text)
            {
                Saved = stored;
            }

            throw;
        }
        finally
        {
            if (--saving == 0)
            {
                idle!.SetResult();
                idle = null;
            }
        }
    }

    /// <summary>データベースの今の値を受け取る（同期のあと、開き直したとき）。入力していなければ、表示もその値にする。</summary>
    /// <param name="text">表示している値。</param>
    /// <param name="received">データベースの今の値。</param>
    /// <param name="allowsEmpty">空にして保存できるか。できないものは、空のまま編集を終えると、保存した値に戻る。</param>
    /// <returns>表示を変えるときは、その値。変えないときは null。</returns>
    public string? Receive(string text, string received, bool allowsEmpty)
    {
        if (saving > 0)
        {
            // 受け取った値は、保存する前のものかもしれない
            return null;
        }

        var isUntouched = Conflict is null && text == Saved;
        if (isUntouched || text == received || (!allowsEmpty && text.Length == 0))
        {
            Settle(received);
            return isUntouched ? received : null;
        }

        if (failed)
        {
            Conflict = received == stored ? null : received;
        }
        else
        {
            // 編集している途中。編集しているほうを残す（同期の形式 3.10）
            stored = received;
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

    private void Settle(string current)
    {
        Saved = stored = current;
        Conflict = null;
        failed = false;
    }
}
