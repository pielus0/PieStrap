// Counts how many people open PieStrap. Only totals per day and month are stored:
// no IP address, ID, account name or version. The app itself makes sure it reports once a day.
const COUNT = "INSERT INTO counts (period, n) VALUES (?, 1) ON CONFLICT (period) DO UPDATE SET n = n + 1";

const day = (offset = 0) => new Date(Date.now() + offset * 86400000).toISOString().slice(0, 10);

export default {
  async fetch(request, env) {
    const url = new URL(request.url);

    if (url.pathname === "/open" && request.method === "POST") {
      // The address is only used in memory to slow down fake requests.
      const ip = request.headers.get("cf-connecting-ip") ?? "";
      if (env.LIMIT && !(await env.LIMIT.limit({ key: ip })).success) return new Response(null, { status: 429 });
      const periods = [day()];
      if (url.searchParams.get("month") === "1") periods.push(day().slice(0, 7));
      await env.DB.batch(periods.map((p) => env.DB.prepare(COUNT).bind(p)));
      return new Response(null, { status: 204 });
    }

    if (url.pathname === "/stats" && request.method === "GET") {
      const lastMonth = new Date(`${day().slice(0, 7)}-01T00:00:00Z`);
      lastMonth.setUTCDate(0);
      const wanted = { today: day(), yesterday: day(-1), month: day().slice(0, 7), lastMonth: lastMonth.toISOString().slice(0, 7) };
      const { results } = await env.DB.prepare("SELECT period, n FROM counts WHERE period IN (?, ?, ?, ?)").bind(...Object.values(wanted)).all();
      const found = Object.fromEntries(results.map((r) => [r.period, r.n]));
      const stats = Object.fromEntries(Object.entries(wanted).map(([name, period]) => [name, found[period] ?? 0]));
      return Response.json(stats, { headers: { "access-control-allow-origin": "*", "cache-control": "public, max-age=300" } });
    }

    return new Response(null, { status: 404 });
  },
};
