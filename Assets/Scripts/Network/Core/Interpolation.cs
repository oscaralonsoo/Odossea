using System;
using System.Collections.Generic;

// Lab 9: the snapshot buffer of ONE remote thing (a player, a cube, a platform).
//
// Read() stores every state with the server tick it was made at, instead of moving the object.
// Every frame the object asks Sample(RenderClock.ShownTick): the two states around that tick and
// how far between them. What is drawn was a real state; only the movement between two is guessed.
// A lost state is simply skipped: tick 40 to tick 42, tick 41 is halfway.
public class Interpolation<T>
{
    const int Keep = 20;                        // 1 s at 20 ticks per second

    readonly List<(int tick, T state)> m_states = new List<(int, T)>();   // oldest first

    public int Count { get { return m_states.Count; } }
    public int NewestTick { get { return m_states.Count == 0 ? int.MinValue : m_states[m_states.Count - 1].tick; } }
    public T Newest { get { return m_states[m_states.Count - 1].state; } }

    public void Add(int tick, T state)
    {
        // Packets that arrive late are already dropped by the header, but keep the list sorted anyway.
        if (m_states.Count > 0 && tick <= NewestTick)
        {
            if (tick == NewestTick) m_states[m_states.Count - 1] = (tick, state);
            return;
        }
        m_states.Add((tick, state));
        if (m_states.Count > Keep) m_states.RemoveAt(0);
    }

    public void Clear() { m_states.Clear(); }

    // a = the state at or before 'tick', b = the one after it, t = 0..1 between them.
    // Older than everything: the oldest. Newer than everything: the newest, held, not guessed.
    public bool Sample(float tick, out T a, out T b, out float t)
    {
        a = default(T);
        b = default(T);
        t = 0f;
        if (m_states.Count == 0) return false;

        if (tick <= m_states[0].tick)
        {
            a = b = m_states[0].state;
            return true;
        }

        for (int i = 1; i < m_states.Count; i++)
        {
            if (m_states[i].tick < tick) continue;
            a = m_states[i - 1].state;
            b = m_states[i].state;
            t = (tick - m_states[i - 1].tick) / (float)(m_states[i].tick - m_states[i - 1].tick);
            return true;
        }

        a = b = m_states[m_states.Count - 1].state;
        t = 1f;
        return true;
    }
}

// Lab 9: the client's own count of the other side's ticks, with decimals (40.33, 40.67, 41.0...).
// It runs by itself at the sender's pace, 2 ticks behind the newest state, so jitter and loss
// change WHEN packets arrive, not the speed of what is drawn.
public class RenderClock
{
    public const float Delay = 2f;              // ticks behind the newest state (100 ms)

    public float renderTick;
    public int newestTick = int.MinValue;

    public bool Started { get { return newestTick != int.MinValue; } }

    public void Update(float deltaTime, float tickSeconds)
    {
        if (!Started) return;

        // Improvement over the slides: instead of waiting until it is 2 ticks off and jumping,
        // the clock runs up to 10 % faster or slower to stay at the target. No visible jumps
        // when the two PCs do not tick at exactly the same rate.
        float error = (newestTick - Delay) - renderTick;
        float speed = 1f + Math.Max(-0.1f, Math.Min(0.1f, error * 0.05f));
        renderTick += deltaTime / tickSeconds * speed;
    }

    public void OnPacket(int tick)
    {
        bool first = !Started;
        if (tick > newestTick) newestTick = tick;

        float target = newestTick - Delay;
        if (first || Math.Abs(renderTick - target) > 4f) renderTick = target;   // joining, or a long freeze
    }

    public float ShownTick { get { return Math.Min(renderTick, newestTick); } }
}
