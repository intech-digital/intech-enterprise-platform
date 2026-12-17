/* Mẫu email cảnh báo kinh doanh – dùng chung cho máy chủ (gửi mail) và trình duyệt (tab Báo cáo xem trước). */
(function (root, factory) {
  if (typeof module === 'object' && module.exports) module.exports = factory();
  else root.MailTpl = factory();
})(typeof self !== 'undefined' ? self : this, function () {
  'use strict';
  var OPEN = ['moi', 'khao_sat', 'bao_gia', 'cham_soc', 'thuong_thao', 'ket_thuc'];
  var SN = { moi: 'Tiếp nhận', khao_sat: 'Khảo sát', bao_gia: 'Báo giá', cham_soc: 'Chăm sóc', thuong_thao: 'Thương thảo', ket_thuc: 'Chờ xác nhận', trung: 'Trúng', mat: 'Mất' };
  var DEF_TPL = {
    subject: '[Cảnh báo kinh doanh] {so_du_an} dự án cần xử lý – {ngay}',
    intro: 'Hệ thống ghi nhận các dự án dưới đây đang chậm, quá hạn hoặc sắp đến hạn. Anh/chị vui lòng xử lý theo từng mục "Cần làm" và cập nhật trong ứng dụng.',
    outro: 'Trân trọng,\nBan Giám đốc INTECH'
  };
  function esc(s) { return String(s == null ? '' : s).replace(/[&<>"']/g, function (c) { return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]; }); }
  function vnDate() { return new Date(Date.now() + 7 * 36e5).toISOString().slice(0, 10); }
  function days(a, b) { return Math.round((new Date(b + 'T00:00:00Z') - new Date(a + 'T00:00:00Z')) / 864e5); }
  function dvn(s) { return s ? s.slice(8, 10) + '/' + s.slice(5, 7) + '/' + s.slice(0, 4) : '—'; }
  function vnd(n) { return String(Math.round(+n || 0)).replace(/\B(?=(\d{3})+(?!\d))/g, ',') + ' đ'; }
  function fill(s, v) { return String(s || '').replace(/\{(\w+)\}/g, function (m, k) { return v[k] != null ? v[k] : m; }); }
  function lastAct(d) {
    var m = 0; function up(v) { var x = Date.parse(v); if (x > m) m = x; }
    (d.log || []).forEach(function (l) { if (String(l.txt || '').indexOf('Chuyển từ CRM') !== 0) up(l.ts || (l.at + 'T00:00:00+07:00')); });
    if (d.stageAt) up(d.stageAt + 'T00:00:00+07:00'); if (d.createdAt && !d.crmId) up(d.createdAt); return m;
  }
  // Mỗi vấn đề: [loại, mô tả vấn đề, việc cần làm]
  function issues(d, CFG, t) {
    CFG = CFG || {}; t = t || vnDate();
    if (OPEN.indexOf(d.stage) < 0) return [];
    var a = [], dueDays = +CFG.dueDays || 3, staleDays = +CFG.staleDays || 30, lim = +CFG.slowHours || 24;
    var la = lastAct(d), hrs = la ? (Date.now() - la) / 36e5 : 1e9;
    if (hrs > lim && !(d.nextDate && d.nextDate >= t))
      a.push(['over', hrs >= 1e8 ? 'Chưa có hành động nào được ghi nhận' : 'Không có hành động mới trong ' + (hrs < 48 ? Math.round(hrs) + ' giờ' : Math.floor(hrs / 24) + ' ngày'), 'Liên hệ khách hàng và ghi nhận hoạt động chăm sóc mới, kèm việc tiếp theo và hạn']);
    if (d.stage === 'cham_soc' || d.stage === 'moi') {
      if (d.nextDate && d.nextDate < t) a.push(['over', (d.next ? 'Việc "' + d.next + '"' : 'Việc đã hẹn') + ' quá hạn ' + days(d.nextDate, t) + ' ngày (hạn ' + dvn(d.nextDate) + ')', 'Thực hiện ngay hoặc cập nhật lại hạn mới']);
      else if (d.nextDate && days(t, d.nextDate) <= dueDays) a.push(['due', (d.next ? 'Việc "' + d.next + '"' : 'Việc đã hẹn') + (d.nextDate === t ? ' đến hạn hôm nay' : ' đến hạn sau ' + days(t, d.nextDate) + ' ngày (' + dvn(d.nextDate) + ')'), 'Chuẩn bị và thực hiện đúng hạn']);
    }
    if (d.close && d.close < t) a.push(['over', 'Đã quá ngày chốt dự kiến ' + dvn(d.close), 'Cập nhật ngày chốt mới hoặc kết quả Trúng / Mất']);
    var sd = d.stageAt || (d.createdAt || '').slice(0, 10);
    if (sd && days(sd, t) > staleDays) a.push(['stale', 'Đứng ở bước ' + (SN[d.stage] || d.stage) + ' đã ' + days(sd, t) + ' ngày', 'Đẩy sang bước tiếp theo hoặc đánh giá lại khả năng theo dự án']);
    return a;
  }
  /* ---- Doanh số & chỉ tiêu ---- */
  function wonDate(d) { return d.wonDate || d.stageAt || String(d.updatedAt || '').slice(0, 10); }
  function wonVal(d) { return +(d.contractValue || d.value) || 0; }
  // targets: { '2026': { 'Tên sale': [12 số tiền theo tháng] } }
  function salesStats(deals, targets, names, t) {
    t = t || vnDate(); var y = t.slice(0, 4), mo = +t.slice(5, 7), tg = (targets || {})[y] || {};
    return names.map(function (n) {
      var arr = tg[n] || [], won = deals.filter(function (d) { return d.stage === 'trung' && d.sale === n && wonDate(d).slice(0, 4) === y; });
      var mAct = 0, yAct = 0, mTg = +arr[mo - 1] || 0, yTg = 0;
      won.forEach(function (d) { var m = +wonDate(d).slice(5, 7); if (m <= mo) yAct += wonVal(d); if (m === mo) mAct += wonVal(d); });
      for (var i = 0; i < mo; i++) yTg += +arr[i] || 0;
      return { name: n, month: mo, year: y, mTg: mTg, mAct: mAct, yTg: yTg, yAct: yAct, has: arr.some(function (x) { return +x > 0; }) };
    });
  }
  // Tình hình từng sale: khối lượng dự án, chậm tiến độ, doanh số và nguy cơ không đạt
  function teamStats(deals, targets, names, CFG, t) {
    t = t || vnDate();
    var ss = salesStats(deals, targets, names, t);
    var rows = ss.map(function (s) {
      var open = deals.filter(function (d) { return d.sale === s.name && OPEN.indexOf(d.stage) >= 0; });
      var slow = open.filter(function (d) { return issues(d, CFG, t).some(function (x) { return x[0] === 'over'; }); });
      var idle = slow.map(function (d) { var la = lastAct(d); return la ? (Date.now() - la) / 864e5 : null; }).filter(function (x) { return x != null; });
      var near = open.filter(function (d) { return d.stage === 'thuong_thao' || d.stage === 'ket_thuc'; });
      var r = Object.assign({}, s, { open: open.length, openVal: open.reduce(function (a, d) { return a + (+d.value || 0); }, 0), slow: slow.length,
        idle: idle.length ? Math.round(idle.reduce(function (a, b) { return a + b; }, 0) / idle.length) : 0,
        nearVal: near.reduce(function (a, d) { return a + (+d.value || 0); }, 0) });
      // Nguy cơ không đạt doanh số lũy kế
      var gap = r.yTg - r.yAct;
      if (!r.yTg) { r.risk = ''; r.riskTxt = 'Chưa đặt chỉ tiêu'; }
      else if (gap <= 0) { r.risk = 'low'; r.riskTxt = 'Đã đạt chỉ tiêu lũy kế'; }
      else if (gap > r.nearVal) { r.risk = 'high'; r.riskTxt = 'Còn thiếu ' + vnd(gap) + ', dự án sắp chốt chỉ ' + vnd(r.nearVal); }
      else if (r.slow > r.open / 2) { r.risk = 'mid'; r.riskTxt = 'Đủ dự án sắp chốt để bù ' + vnd(gap) + ' nhưng nhiều dự án đang chậm'; }
      else { r.risk = 'mid'; r.riskTxt = 'Còn thiếu ' + vnd(gap) + ', cần chốt các dự án đang thương thảo / chờ xác nhận'; }
      return r;
    });
    var avg = rows.length ? rows.reduce(function (a, r) { return a + r.open; }, 0) / rows.length : 0;
    rows.forEach(function (r) { r.load = !avg ? '' : r.open >= avg * 1.5 && r.open >= 3 ? 'nhiều' : r.open <= avg * 0.5 ? 'ít' : 'bình thường'; r.avg = Math.round(avg * 10) / 10; });
    return rows.sort(function (a, b) { return b.open - a.open; });
  }
  /* ---- Khối kinh doanh & sale hiển thị ---- */
  var DEF_BLOCKS = ['Khối Xây lắp HN', 'Khối Xây lắp HCM', 'Khối Thương mại'];
  function blockList(mail) { var b = (mail && Array.isArray(mail.blocks) && mail.blocks.length) ? mail.blocks : DEF_BLOCKS.map(function (n) { return { name: n, members: [] }; }); return b.filter(function (x) { return x && x.name; }); }
  function shownTeam(team, mail) { var sh = mail && Array.isArray(mail.teamShow) ? mail.teamShow : null; return sh ? team.filter(function (r) { return sh.indexOf(r.name) >= 0; }) : team; }
  function blockStats(team, mail) {
    var bl = blockList(mail), used = {}, out = [];
    var sum = function (name, rs, extra) {
      var o = { name: name, n: rs.length, open: 0, openVal: 0, slow: 0, mTg: 0, mAct: 0, yTg: 0, yAct: 0, nearVal: 0, extra: !!extra };
      rs.forEach(function (r) { ['open', 'openVal', 'slow', 'mTg', 'mAct', 'yTg', 'yAct', 'nearVal'].forEach(function (k) { o[k] += +r[k] || 0; }); });
      var gap = o.yTg - o.yAct;
      o.risk = !o.yTg ? '' : gap <= 0 ? 'low' : gap > o.nearVal ? 'high' : 'mid';
      return o;
    };
    bl.forEach(function (b) { var ms = b.members || []; var rs = team.filter(function (r) { return ms.indexOf(r.name) >= 0 && !used[r.name]; }); rs.forEach(function (r) { used[r.name] = 1; }); out.push(sum(b.name, rs)); });
    var rest = team.filter(function (r) { return !used[r.name] && (r.open || r.mTg || r.yTg || r.yAct); });
    if (rest.length) out.push(sum('Chưa xếp khối', rest, true));
    if (out.length) { var tot = sum('TỔNG CỘNG', team.filter(function (r) { return used[r.name] || rest.indexOf(r) >= 0; })); tot.total = true; out.push(tot); }
    return out;
  }
  function pct(a, b) { return b ? Math.round(a * 100 / b) : null; }
  function statusCell(a, b) {
    if (!b) return '<span style="color:#6b7480">chưa đặt chỉ tiêu</span>';
    var p = pct(a, b), ok = a >= b;
    return '<b style="color:' + (ok ? '#1f8a5b' : '#c62828') + '">' + (ok ? 'ĐẠT' : 'CHƯA ĐẠT') + '</b> (' + p + '%)' + (ok ? '' : '<br><span style="color:#6b7480;font-size:12px">còn thiếu ' + vnd(b - a) + '</span>');
  }
  /* ---- Mẫu email ---- */
  // o = { name, scope:'self'|'company'|'all', scopeLabel, rows:[{d,a}], custName:fn, tpl, stats:[...], app, t }
  function render(o) {
    var t = o.t || vnDate(), tpl = Object.assign({}, DEF_TPL, o.tpl || {}), rows = o.rows || [];
    var cnt = { over: 0, due: 0, stale: 0 };
    rows.forEach(function (r) { var ks = {}; r.a.forEach(function (x) { ks[x[0]] = 1; }); Object.keys(ks).forEach(function (k) { cnt[k] = (cnt[k] || 0) + 1; }); });
    var vars = { ten: o.name, ngay: dvn(t), so_du_an: rows.length, so_cham: cnt.over, pham_vi: o.scopeLabel || '' };
    var subject = fill(tpl.subject, vars);
    var box = 'border:1px solid #e3e7ec;border-radius:8px;';
    var chip = function (n, label, bg, fg) { return '<td style="padding:10px 14px;background:' + bg + ';border-radius:8px;text-align:center"><div style="font-size:22px;font-weight:700;color:' + fg + '">' + n + '</div><div style="font-size:12px;color:#4a5562">' + label + '</div></td><td style="width:8px"></td>'; };
    var h = '<div style="font-family:Arial,Helvetica,sans-serif;color:#1f2933;max-width:820px;margin:0 auto;font-size:14px;line-height:1.5">';
    h += '<div style="background:#111a22;color:#fff;padding:14px 18px;border-radius:8px 8px 0 0"><div style="font-size:12px;letter-spacing:.08em;color:#9fd3b8">INTECH · QUẢN LÝ KINH DOANH DỰ ÁN</div><div style="font-size:18px;font-weight:700;margin-top:2px">Báo cáo cảnh báo ngày ' + dvn(t) + '</div></div>';
    h += '<div style="' + box + 'border-top:0;border-radius:0 0 8px 8px;padding:16px 18px">';
    h += '<p style="margin:0 0 8px">Chào <b>' + esc(o.name) + '</b>,</p><p style="margin:0 0 14px">' + esc(fill(tpl.intro, vars)).replace(/\n/g, '<br>') + '</p>';
    // Doanh số theo khối
    var bk = o.blocks || [];
    if (bk.length && o.scope !== 'self') {
      var mo2 = (o.team && o.team[0] && o.team[0].month) || +String(t).slice(5, 7);
      var rk = function (r) { return r.risk === 'high' ? '<b style="color:#c62828">NGUY CƠ CAO</b>' : r.risk === 'mid' ? '<b style="color:#b26a00">CẦN THEO DÕI</b>' : r.risk === 'low' ? '<b style="color:#1f8a5b">ĐÃ ĐẠT</b>' : '<span style="color:#6b7480">—</span>'; };
      h += '<div style="font-weight:700;font-size:15px;margin:4px 0 6px">Doanh số theo khối</div>';
      h += '<table cellpadding="7" cellspacing="0" style="border-collapse:collapse;width:100%;font-size:12.5px;margin-bottom:14px;' + box + '"><tr style="background:#f1f4f7;text-align:left"><th>Khối</th><th>Đang theo</th><th>Chậm tiến độ</th><th>Tháng ' + mo2 + ' (đạt / chỉ tiêu)</th><th>Lũy kế T1–T' + mo2 + '</th><th>Nguy cơ</th></tr>';
      bk.forEach(function (r) {
        h += '<tr style="border-top:1px solid #e3e7ec;vertical-align:top' + (r.total ? ';background:#f8fafb;font-weight:600' : '') + '"><td><b>' + esc(r.name) + '</b><br><span style="color:#6b7480;font-size:12px">' + (r.total ? '' : r.n + ' sale') + '</span></td><td>' + r.open + ' dự án<br><span style="color:#4a5562">' + vnd(r.openVal) + '</span></td><td>' + (r.slow ? '<b style="color:#c62828">' + r.slow + '/' + r.open + '</b>' : '<span style="color:#1f8a5b">Không</span>') + '</td><td>' + vnd(r.mAct) + '<br>/ ' + vnd(r.mTg) + '<br>' + statusCell(r.mAct, r.mTg) + '</td><td>' + vnd(r.yAct) + '<br>/ ' + vnd(r.yTg) + '<br>' + statusCell(r.yAct, r.yTg) + '</td><td>' + rk(r) + '</td></tr>';
      });
      h += '</table>';
    }
    // Tình hình từng sale (khối lượng, chậm tiến độ, doanh số, nguy cơ)
    var tm = o.team || [];
    if (tm.length) {
      var y = tm[0].year, mo = tm[0].month;
      var riskBadge = function (r) { var c = r.risk === 'high' ? '#c62828' : r.risk === 'mid' ? '#b26a00' : r.risk === 'low' ? '#1f8a5b' : '#6b7480', l = r.risk === 'high' ? 'NGUY CƠ CAO' : r.risk === 'mid' ? 'CẦN THEO DÕI' : r.risk === 'low' ? 'AN TOÀN' : '—'; return '<b style="color:' + c + '">' + l + '</b><br><span style="color:#4a5562;font-size:12px">' + esc(r.riskTxt) + '</span>'; };
      var loadTxt = function (r) { return r.load === 'nhiều' ? '<b style="color:#b26a00">Nhiều dự án</b>' : r.load === 'ít' ? '<b style="color:#2f6fb0">Ít dự án</b>' : 'Bình thường'; };
      if (o.scope === 'self') {
        var r = tm[0];
        h += '<div style="' + box + 'padding:12px 14px;margin:0 0 14px;background:#f8fafb"><div style="font-weight:700;font-size:15px;margin-bottom:6px">Tình hình của bạn</div>';
        h += '<div>• Đang theo <b>' + r.open + '</b> dự án (giá trị ' + vnd(r.openVal) + ') – ' + loadTxt(r) + ' so với trung bình ' + r.avg + ' dự án/người.</div>';
        h += '<div>• Chậm tiến độ: <b style="color:' + (r.slow ? '#c62828' : '#1f8a5b') + '">' + r.slow + '/' + r.open + '</b> dự án' + (r.slow ? ', trung bình ' + r.idle + ' ngày không có hành động' : '') + '.</div>';
        if (r.mTg || r.yTg) {
          h += '<div>• Doanh số tháng ' + mo + ': ' + vnd(r.mAct) + ' / ' + vnd(r.mTg) + ' – ' + statusCell(r.mAct, r.mTg).replace(/<br>/g, ' ') + '.</div>';
          h += '<div>• Lũy kế T1–T' + mo + '/' + y + ': ' + vnd(r.yAct) + ' / ' + vnd(r.yTg) + ' – ' + statusCell(r.yAct, r.yTg).replace(/<br>/g, ' ') + '.</div>';
        }
        h += '<div>• Nguy cơ không đạt doanh số: ' + riskBadge(r).replace('<br>', ' – ') + '</div></div>';
      } else {
        var many = tm.filter(function (r) { return r.load === 'nhiều'; }).map(function (r) { return r.name; }), few = tm.filter(function (r) { return r.load === 'ít'; }).map(function (r) { return r.name; }), hi = tm.filter(function (r) { return r.risk === 'high'; }).map(function (r) { return r.name; }), sl = tm.filter(function (r) { return r.slow; }).sort(function (a, b) { return b.slow - a.slow; });
        h += '<div style="font-weight:700;font-size:15px;margin:4px 0 6px">Tình hình từng sale</div>';
        h += '<ul style="margin:0 0 10px;padding-left:20px">';
        h += '<li>Đang theo <b>nhiều</b> dự án: ' + (many.length ? esc(many.join(', ')) : 'không có') + ' · <b>ít</b> dự án: ' + (few.length ? esc(few.join(', ')) : 'không có') + ' (trung bình ' + tm[0].avg + ' dự án/người).</li>';
        h += '<li>Chậm tiến độ nhiều nhất: ' + (sl.length ? sl.slice(0, 3).map(function (r) { return esc(r.name) + ' (' + r.slow + '/' + r.open + ' dự án, TB ' + r.idle + ' ngày không hành động)'; }).join('; ') : 'không có') + '.</li>';
        h += '<li>Nguy cơ <b style="color:#c62828">không đạt doanh số</b>: ' + (hi.length ? esc(hi.join(', ')) : 'không có') + '.</li></ul>';
        h += '<table cellpadding="7" cellspacing="0" style="border-collapse:collapse;width:100%;font-size:12.5px;margin-bottom:14px;' + box + '"><tr style="background:#f1f4f7;text-align:left"><th>Sale</th><th>Đang theo</th><th>Chậm tiến độ</th><th>Tháng ' + mo + ' (đạt / chỉ tiêu)</th><th>Lũy kế T1–T' + mo + '</th><th>Nguy cơ không đạt</th></tr>';
        tm.forEach(function (r) {
          h += '<tr style="border-top:1px solid #e3e7ec;vertical-align:top"><td><b>' + esc(r.name) + '</b></td><td>' + r.open + ' dự án<br><span style="color:#4a5562">' + vnd(r.openVal) + '</span><br>' + loadTxt(r) + '</td><td>' + (r.slow ? '<b style="color:#c62828">' + r.slow + '/' + r.open + '</b><br><span style="color:#4a5562">TB ' + r.idle + ' ngày</span>' : '<span style="color:#1f8a5b">Không</span>') + '</td><td>' + vnd(r.mAct) + '<br>/ ' + vnd(r.mTg) + '<br>' + statusCell(r.mAct, r.mTg) + '</td><td>' + vnd(r.yAct) + '<br>/ ' + vnd(r.yTg) + '<br>' + statusCell(r.yAct, r.yTg) + '</td><td>' + riskBadge(r) + '</td></tr>';
        });
        h += '</table>';
      }
    }
    // Tổng quan
    h += '<table cellpadding="0" cellspacing="0" style="margin:0 0 14px"><tr>' + chip(rows.length, 'dự án cần xử lý', '#eef1f4', '#1f2933') + chip(cnt.over || 0, 'chậm / quá hạn', '#fdecea', '#c62828') + chip(cnt.due || 0, 'sắp đến hạn', '#fff4e0', '#b26a00') + chip(cnt.stale || 0, 'đứng giai đoạn lâu', '#eef1f4', '#4a5562') + '</tr></table>';
    if (!rows.length) h += '<p style="color:#1f8a5b"><b>Không có dự án nào cần cảnh báo.</b> Cảm ơn anh/chị đã cập nhật đầy đủ.</p>';
    // Danh sách dự án theo sale
    var groups = {};
    rows.forEach(function (r) { var k = r.d.sale || 'Chưa giao sale'; (groups[k] = groups[k] || []).push(r); });
    var gk = Object.keys(groups).sort(function (a, b) { return groups[b].length - groups[a].length; });
    var single = o.scope === 'self';
    gk.forEach(function (k) {
      if (!single) h += '<div style="font-weight:700;font-size:15px;margin:16px 0 6px;padding-bottom:4px;border-bottom:2px solid #1f8a5b">' + esc(k) + ' – ' + groups[k].length + ' dự án</div>';
      groups[k].forEach(function (r, i) {
        var d = r.d, red = r.a.some(function (x) { return x[0] === 'over'; });
        h += '<table cellpadding="0" cellspacing="0" style="width:100%;margin:0 0 10px;' + box + 'border-left:4px solid ' + (red ? '#c62828' : '#e0a030') + '"><tr><td style="padding:10px 12px">';
        h += '<div style="font-size:15px;font-weight:700">' + (single ? (i + 1) + '. ' : '') + esc(d.name) + '</div>';
        h += '<div style="color:#4a5562;font-size:12.5px;margin:2px 0 8px">Khách hàng: <b>' + esc(o.custName ? o.custName(d.cid) : '') + '</b> · Giai đoạn: <b>' + esc(SN[d.stage] || d.stage) + '</b>' + (d.value ? ' · Giá trị: ' + vnd(d.value) : '') + (d.next ? ' · Việc tiếp theo: ' + esc(d.next) + (d.nextDate ? ' (' + dvn(d.nextDate) + ')' : '') : '') + '</div>';
        h += '<table cellpadding="4" cellspacing="0" style="width:100%;font-size:13px">';
        r.a.forEach(function (x) {
          var c = x[0] === 'over' ? '#c62828' : x[0] === 'due' ? '#b26a00' : '#4a5562', lb = x[0] === 'over' ? 'Chậm / quá hạn' : x[0] === 'due' ? 'Sắp đến hạn' : 'Đứng lâu';
          h += '<tr><td style="width:120px;vertical-align:top"><span style="display:inline-block;padding:1px 8px;border-radius:10px;background:' + c + ';color:#fff;font-size:11px;white-space:nowrap">' + lb + '</span></td><td style="vertical-align:top"><b>Vấn đề:</b> ' + esc(x[1]) + '<br><span style="color:#1f8a5b"><b>Cần làm:</b> ' + esc(x[2]) + '</span></td></tr>';
        });
        h += '</table></td></tr></table>';
      });
    });
    if (o.app) h += '<p style="margin:16px 0 4px"><a href="' + esc(o.app) + '/#canh-bao" style="background:#1f8a5b;color:#fff;padding:9px 16px;border-radius:6px;text-decoration:none;font-weight:700">Mở ứng dụng để cập nhật</a></p>';
    h += '<p style="margin:16px 0 0">' + esc(fill(tpl.outro, vars)).replace(/\n/g, '<br>') + '</p>';
    h += '</div><p style="color:#9aa5b1;font-size:11.5px;margin:8px 4px">Email tự động từ hệ thống Quản lý kinh doanh dự án INTECH. Cập nhật hành động / kế hoạch trong ứng dụng để hết cảnh báo.</p></div>';
    return { subject: subject, html: h, count: rows.length, over: cnt.over || 0 };
  }
  return { OPEN: OPEN, SN: SN, DEF_TPL: DEF_TPL, issues: issues, salesStats: salesStats, teamStats: teamStats, blockStats: blockStats, shownTeam: shownTeam, blockList: blockList, DEF_BLOCKS: DEF_BLOCKS, render: render, vnDate: vnDate, vnd: vnd, dvn: dvn };
});
