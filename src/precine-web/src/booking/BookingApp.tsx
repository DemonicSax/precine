import { useCallback, useEffect, useRef, useState } from 'react';
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr';
import { Alert, Button, Card, Chip } from '../components/ui';
import { SiteHeader } from '../components/SiteHeader';
import { useResource } from '../catalog/api';
import type { Movie, Showtime } from '../catalog/api';
import { BookingError, bookingRequest, customerTypes, money, showtimeDate, showtimeLabel, specialWarning, typeLabels } from './api';
import type { CustomerType, Quote, Sale, SeatMap, Session } from './api';
import './booking.css';
import { Receipt } from './Receipt';
import { FoodPicker } from './FoodPicker';
import { BookingSummary, ShowtimeStep } from './ShowtimeStep';

type Counts = Record<CustomerType, number>;
type PendingPayment = { sessionId: string; body: { quoteToken: string; paymentMethod: 'Online'; idempotencyKey: string; demoResult: 'Success' | 'Failure' } };
function recoveryStorageKey(movieId: number, showtimeId: number, token: string) {
  try {
    const payload = JSON.parse(atob(token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/'))) as { sub?: string };
    // This is a local cache namespace only. API authentication/ownership remains authoritative.
    return /^customer:\d+$/.test(payload.sub ?? '') ? `precine.payment.pending:${payload.sub}:${movieId}:${showtimeId}` : '';
  } catch { return ''; }
}
function readRecovery(key: string): PendingPayment | null {
  if (!key) return null;
  try {
    const saved = JSON.parse(sessionStorage.getItem(key) ?? 'null') as PendingPayment | null;
    return saved && /^[0-9a-f-]{36}$/i.test(saved.sessionId) && /^[0-9a-f]{64}$/i.test(saved.body.quoteToken) && saved.body.paymentMethod === 'Online' && ['Success', 'Failure'].includes(saved.body.demoResult) && /^[0-9a-f-]{36}$/i.test(saved.body.idempotencyKey) ? saved : null;
  } catch { return null; }
}
const initialCounts: Counts = { Adult: 1, Child: 0, Senior: 0, Student: 0 };
const currentYear = new Date().getFullYear();
const countTotal = (counts: Counts) => customerTypes.reduce((sum, type) => sum + counts[type], 0);
function countsFromSession(session: Session): Counts { const counts = { Adult: 0, Child: 0, Senior: 0, Student: 0 }; for (const seat of session.seats) counts[seat.customerType]++; return counts; }
function defaultTypes(counts: Counts) { return customerTypes.flatMap(type => Array.from({ length: counts[type] }, () => type)); }

export function BookingApp({ movieId, showtimeId, saleId, startAtSeats }: { movieId: number; showtimeId: number; saleId: string; startAtSeats: boolean }) {
  const token = sessionStorage.getItem('precine.customer.token') ?? '';
  const recoveryKey = recoveryStorageKey(movieId, showtimeId, token);
  const movie = useResource<Movie>(`/api/v1/catalog/movies/${movieId}`);
  const showtimes = useResource<Showtime[]>(`/api/v1/catalog/movies/${movieId}/showtimes`);
  const [map, setMap] = useState<SeatMap | null>(null);
  const [session, setSession] = useState<Session | null>(null);
  const [counts, setCounts] = useState<Counts>(initialCounts);
  const [assignmentDraft, setAssignmentDraft] = useState<Record<number, CustomerType>>({});
  const [quote, setQuoteState] = useState<Quote | null>(null);
  const [sale, setSale] = useState<Sale | null>(null);
  const [paymentUncertain, setPaymentUncertain] = useState(() => !!readRecovery(recoveryKey));
  const [step, setStep] = useState(startAtSeats && showtimeId ? 2 : 1);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [notice, setNotice] = useState('');
  const [live, setLive] = useState('Đang kết nối…');
  const [clock, setClock] = useState({ server: 0, local: 0 });
  const [localNow, setLocalNow] = useState(0);
  const ownerSession = useRef<Session | null>(null);
  const restored = useRef(false);
  const paymentKey = useRef<{ token: string; result: string; key: string } | null>(null);
  const pendingPayment = useRef<PendingPayment | null>(readRecovery(recoveryKey));
  const mutation = useRef(false);
  const refreshNumber = useRef(0);
  const quoteSnapshot = useRef<Quote | null>(null);
  const [date, setDate] = useState('');
  const [format, setFormat] = useState('');
  function setQuote(value: Quote | null) { quoteSnapshot.current = value; setQuoteState(value); }
  function setPendingPayment(value: PendingPayment | null) {
    pendingPayment.current = value;
    if (recoveryKey) {
      if (value) sessionStorage.setItem(recoveryKey, JSON.stringify(value));
      else sessionStorage.removeItem(recoveryKey);
    }
  }
  const updateClock = (serverNowUtc: string) => { const local = performance.now(); setClock({ server: Date.parse(serverNowUtc), local }); setLocalNow(local); };
  const refresh = useCallback(async () => {
    if (!token || !showtimeId || mutation.current) return;
    const requestNumber = ++refreshNumber.current;
    try {
      const next = await bookingRequest<SeatMap>(`showtimes/${showtimeId}/seats`, token);
      if (requestNumber !== refreshNumber.current || mutation.current) return;
      updateClock(next.serverNowUtc);
      setMap(next);
      // A missing hold can mean the sale committed while its HTTP response was lost.
      // Only replay of the exact payment request resolves that outcome.
      if (pendingPayment.current) return;
      const previous = ownerSession.current;
      ownerSession.current = next.session;
      setSession(next.session);
      if (!restored.current) {
        restored.current = true;
        if (next.session) { setCounts(countsFromSession(next.session)); setAssignmentDraft(Object.fromEntries(next.session.seats.map(seat => [seat.seatId, seat.customerType]))); setStep(2); }
      }
      if (previous && !next.session) { setQuote(null); setStep(2); setNotice('Phiên giữ ghế đã hết hạn, được nhả hoặc thay thế. Hãy chọn ghế lại từ đầu.'); }
      if (previous && next.session && previous.revision !== next.session.revision) setAssignmentDraft(Object.fromEntries(next.session.seats.map(seat => [seat.seatId, seat.customerType])));
      const currentQuote = quoteSnapshot.current;
      if (previous && next.session && (previous.revision !== next.session.revision || next.session.requiresAssignmentChange || next.session.requiresCartChange || (currentQuote && next.ageRatingCode !== currentQuote.ageRatingCode))) { setQuote(null); setStep(current => Math.min(current, 3)); }
      if (next.session?.requiresCartChange) { setQuote(null); setStep(3); setError('Món trong giỏ đã ngừng bán. Hãy chủ động bỏ hoặc đổi món; hạn giữ ghế không đổi.'); }
      if (next.session?.requiresAssignmentChange) { setQuote(null); setStep(3); setError('Phim hiện không cho phép vé Trẻ em. Hãy sửa số lượng và gán lại loại vé hợp lệ; ghế vẫn giữ đến hạn cũ.'); }
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Không thể tải sơ đồ ghế.'); }
  }, [showtimeId, token]);

  useEffect(() => {
    if (!token || !showtimeId || sale || saleId) return;
    const initialRefresh = window.setTimeout(() => void refresh(), 0);
    const poll = window.setInterval(() => void refresh(), 8000);
    const connection = new HubConnectionBuilder().withUrl('/hubs/seats', { accessTokenFactory: () => token }).withAutomaticReconnect().configureLogging(LogLevel.None).build();
    let disposed = false;
    connection.on('SeatsChanged', (event: { showtimeId: number }) => { if (event.showtimeId === showtimeId) void refresh(); });
    connection.onreconnecting(() => setLive('Đang kết nối lại · tự cập nhật dự phòng'));
    connection.onreconnected(async () => { try { await connection.invoke('JoinShowtime', showtimeId); if (!disposed) { setLive('Đồng bộ trực tiếp'); void refresh(); } } catch { if (!disposed) setLive('Tự cập nhật mỗi 8 giây'); } });
    connection.onclose(() => { if (!disposed) setLive('Tự cập nhật mỗi 8 giây'); });
    void connection.start().then(async () => { if (disposed) return; await connection.invoke('JoinShowtime', showtimeId); if (!disposed) { setLive('Đồng bộ trực tiếp'); void refresh(); } }).catch(() => { if (!disposed) setLive('Tự cập nhật mỗi 8 giây'); });
    return () => { disposed = true; window.clearTimeout(initialRefresh); window.clearInterval(poll); void connection.stop(); };
  }, [refresh, token, showtimeId, sale, saleId]);

  useEffect(() => {
    if (!saleId || !token) return;
    let active = true;
    void bookingRequest<Sale>(`sales/${saleId}`, token).then(receipt => {
      if (!active) return;
      if (receipt.showtimeId !== showtimeId || receipt.tickets.some(ticket => !ticket.movieTitle)) throw new Error('Vé không thuộc suất chiếu này.');
      ownerSession.current = null; setSale(receipt); setSession(null);
    }).catch(cause => { if (active) setError(cause instanceof Error ? cause.message : 'Không thể tải vé điện tử.'); });
    return () => { active = false; };
  }, [saleId, showtimeId, token]);

  useEffect(() => {
    const timer = window.setInterval(() => setLocalNow(performance.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  useEffect(() => {
    function release() {
      const current = ownerSession.current;
      if (current && token && !pendingPayment.current) void fetch(`/api/v1/booking/sessions/${current.id}`, { method: 'DELETE', headers: { Authorization: `Bearer ${token}` }, keepalive: true }).catch(() => undefined);
    }
    // SPA navigation releases the hold; browser reload restores its original deadline.
    // Closed/offline browsers are cleaned by the server's five-minute expiry.
    return release;
  }, [token]);

  const remaining = session ? Math.max(0, Math.ceil((Date.parse(session.expiresAtUtc) - (clock.server + localNow - clock.local)) / 1000)) : null;
  const expired = remaining === 0;
  const totalCount = countTotal(counts);
  const held = session?.seats ?? [];
  const special = held.some(seat => seat.customerType !== 'Adult') || counts.Child + counts.Senior + counts.Student > 0;
  const assignmentsMatch = !!session && customerTypes.every(type => held.filter(seat => (assignmentDraft[seat.seatId] ?? seat.customerType) === type).length === counts[type]);
  const route = `/booking/${movieId}${showtimeId ? `?showtime=${showtimeId}${saleId ? `&sale=${saleId}` : startAtSeats ? '&step=seats' : ''}` : ''}`;
  const openDates = [...new Set((showtimes.data ?? []).map(item => showtimeDate(item.startsAtUtc)))];
  const selectedDate = date || openDates.find(item => showtimes.data?.some(showtime => showtime.id === showtimeId && showtimeDate(showtime.startsAtUtc) === item)) || openDates[0];
  const formats = [...new Set((showtimes.data ?? []).map(item => item.formatCode))];
  const visibleShowtimes = (showtimes.data ?? []).filter(item => showtimeDate(item.startsAtUtc) === selectedDate && (!format || item.formatCode === format));
  const selectedShowtime = visibleShowtimes.find(item => item.id === showtimeId);
  async function run(action: () => Promise<void>) {
    if (mutation.current) return;
    mutation.current = true;
    ++refreshNumber.current;
    setBusy(true); setError(''); setNotice('');
    try { await action(); }
    catch (cause) {
      setError(cause instanceof TypeError ? 'Không thể kết nối hệ thống. Kiểm tra kết nối và thử lại.' : cause instanceof Error ? cause.message : 'Chưa thể thực hiện.');
      if (cause instanceof BookingError && cause.code === 'FOOD_HIDDEN') { setQuote(null); setStep(3); }
      if (cause instanceof BookingError && cause.code === 'CUSTOMER_TYPE_NOT_ALLOWED') { setQuote(null); setStep(3); }
      if (cause instanceof BookingError && cause.code === 'QUOTE_CHANGED' && ownerSession.current) {
        try { const next = await bookingRequest<Quote>(`sessions/${ownerSession.current.id}/quote`, token); setQuote(next); updateClock(next.serverNowUtc); setStep(4); setNotice('Báo giá mới đã cập nhật. Kiểm tra và bấm Đến thanh toán để xác nhận lại.'); } catch { setQuote(null); setStep(3); }
      }
    } finally { mutation.current = false; setBusy(false); if (!sale) void refresh(); }
  }
  async function saveSeats(ids: number[], types: CustomerType[]) {
    const current = ownerSession.current;
    const next = await bookingRequest<Session>(current ? `sessions/${current.id}` : 'sessions', token, current ? 'PUT' : 'POST', { showtimeId, seatIds: ids, customerTypes: types }, current?.revision);
    ownerSession.current = next; setSession(next); setAssignmentDraft(Object.fromEntries(next.seats.map(seat => [seat.seatId, seat.customerType]))); updateClock(next.serverNowUtc); setQuote(null);
  }
  function selectSeat(id: number) {
    void run(async () => {
      const index = held.findIndex(seat => seat.seatId === id);
      if (index >= 0 && held.length === 1) {
        await bookingRequest(`sessions/${ownerSession.current!.id}`, token, 'DELETE');
        ownerSession.current = null; setSession(null); setAssignmentDraft({}); setQuote(null);
        return;
      }
      if (index < 0 && held.length >= totalCount) { setNotice('Đã đủ số ghế theo số lượng vé. Bỏ bớt ghế trước khi chọn ghế khác.'); return; }
      const selected = index >= 0 ? held.filter(seat => seat.seatId !== id) : [...held, { seatId: id, code: '', tier: '', customerType: defaultTypes(counts).find(type => held.filter(seat => seat.customerType === type).length < counts[type]) ?? 'Adult' }];
      await saveSeats(selected.map(seat => seat.seatId), selected.map(seat => seat.customerType));
    });
  }
  function changeFood(itemId: number, quantity: number) { void run(async () => {
    const current = ownerSession.current;
    if (!current) throw new Error('Hãy chọn ghế trước khi thêm món.');
    const items = (current.cart ?? []).filter(item => item.itemId !== itemId).map(item => ({ itemId: item.itemId, quantity: item.quantity }));
    if (quantity > 0) items.push({ itemId, quantity });
    const next = await bookingRequest<Session>(`sessions/${current.id}/cart`, token, 'PUT', { items }, current.revision);
    ownerSession.current = next; setSession(next); updateClock(next.serverNowUtc); setQuote(null); setStep(3);
    setNotice('Giỏ đã cập nhật. Lấy báo giá mới và xác nhận lại trước khi thanh toán. Hạn giữ ghế không đổi.');
  }); }
  function abandon() { void run(async () => { if (ownerSession.current) await bookingRequest(`sessions/${ownerSession.current.id}`, token, 'DELETE'); ownerSession.current = null; setSession(null); setQuote(null); setStep(1); restored.current = true; }); }
  function loadQuote() { void run(async () => {
    if (!session || held.length !== totalCount || !assignmentsMatch) throw new Error('Số ghế và số lượng từng loại vé cần khớp.');
    if (held.some(seat => assignmentDraft[seat.seatId] && assignmentDraft[seat.seatId] !== seat.customerType)) await saveSeats(held.map(seat => seat.seatId), held.map(seat => assignmentDraft[seat.seatId] ?? seat.customerType));
    const next = await bookingRequest<Quote>(`sessions/${session.id}/quote`, token); setQuote(next); updateClock(next.serverNowUtc); setStep(4);
  }); }
  function pay(result: 'Success' | 'Failure') { void run(async () => {
    if (!pendingPayment.current) {
      if (!session || !quote) throw new Error('Hãy lấy báo giá mới trước khi thanh toán.');
      if (paymentKey.current?.token !== quote.quoteToken || paymentKey.current.result !== result) paymentKey.current = { token: quote.quoteToken, result, key: crypto.randomUUID() };
      setPendingPayment({ sessionId: session.id, body: { quoteToken: quote.quoteToken, paymentMethod: 'Online', idempotencyKey: paymentKey.current.key, demoResult: result } });
    }
    const pending = pendingPayment.current;
    if (!pending) throw new Error('Không tìm thấy yêu cầu thanh toán cần kiểm tra.');
    let paid: Sale;
    try { paid = await bookingRequest<Sale>(`sessions/${pending.sessionId}/payments`, token, 'POST', pending.body); }
    catch (cause) {
      // Network failures, unreadable responses and 5xx do not prove a rollback.
      // A definitive 4xx ends this attempt; quote/age handling then runs normally.
      if (cause instanceof BookingError && cause.status >= 400 && cause.status < 500) {
        setPendingPayment(null); setPaymentUncertain(false);
      } else {
        setPaymentUncertain(true);
        throw new Error('Chưa biết kết quả thanh toán vì kết nối bị gián đoạn. Thử lại cùng giao dịch để lấy kết quả; không tạo giao dịch mới.');
      }
      throw cause;
    }
    setPendingPayment(null); setPaymentUncertain(false);
    ownerSession.current = null; setSession(null); setSale(paid); setStep(6); setQuote(null);
    location.hash = `/booking/${movieId}?showtime=${showtimeId}&sale=${paid.id}`;
  }); }

  return <div className={`page catalog-page${step === 1 ? ' showtime-step' : ''}`}><SiteHeader active="movies"/><main className="catalog-main booking-main" id="booking-main"><a className="button button-link back-link" href={`#/movies/${movieId}`}>← Chi tiết phim</a>
    <div className="booking-heading"><div><span className="catalog-eyebrow">PRECINE · ĐẶT VÉ ONLINE</span><h1>{movie.data?.title ?? 'Đặt vé xem phim'}</h1><p>Chọn suất, chọn ghế và xác nhận thanh toán.</p></div>{session && <div className={`hold-clock ${expired ? 'expired' : ''}`} data-testid="countdown" aria-label="Thời gian giữ ghế"><span>{expired ? 'Hết hạn giữ ghế' : 'Thời gian giữ ghế'}</span><strong>{Math.floor((remaining ?? 0) / 60).toString().padStart(2, '0')}:{((remaining ?? 0) % 60).toString().padStart(2, '0')}</strong><small>Không gia hạn khi chuyển bước</small></div>}</div>
    {error && <Alert tone="error">{error}</Alert>}{notice && <Alert>{notice}</Alert>}
    {!token ? <Card className="booking-gate"><h2>Đăng nhập trước khi chọn ghế</h2><p>Tài khoản khách hàng giúp lưu phiên đặt vé và vé điện tử của bạn.</p><a className="button button-primary" href={`#/account?return=${encodeURIComponent(route)}`}>Đăng nhập để đặt vé</a></Card> : sale ? <Receipt sale={sale}/> : saleId ? <Card className="booking-panel"><h2>Vé điện tử</h2>{!error && <p>Đang tải vé đã mua từ server…</p>}<a className="button button-secondary" href={`#/booking/${movieId}?showtime=${showtimeId}`}>Về đặt vé</a></Card> : paymentUncertain ? <Card className="booking-panel" data-testid="payment-recovery"><h2>Kiểm tra kết quả thanh toán</h2><p>Yêu cầu trước có thể đã thành công. Ghế không còn đang giữ hoặc đồng hồ hết hạn không xác định được kết quả giao dịch.</p><p>Nút dưới gửi lại đúng yêu cầu và mã giao dịch trước, để server trả lại vé đã tạo hoặc thông báo từ chối.</p><Button loading={busy} onClick={() => pay('Success')}>Thử lại cùng giao dịch</Button></Card> : <>
      <ol className="booking-steps" aria-label="Các bước đặt vé">{['Chọn suất', 'Số vé & chọn ghế', 'Gán loại vé', 'Báo giá', 'Thanh toán'].map((label, index) => <li key={label} aria-current={step === index + 1 ? 'step' : undefined}><span>{index + 1}</span>{label}</li>)}</ol>
      <div className="booking-layout"><div className="booking-content">
        {step === 1 && <ShowtimeStep dates={openDates} selectedDate={selectedDate} formats={formats} format={format}
          showtimes={visibleShowtimes} selected={selectedShowtime}
          canContinue={!!selectedShowtime && map?.showtimeId === selectedShowtime.id && !busy && map.isOpenForSale}
          status={showtimes.loading ? <Alert>Đang tải lịch chiếu…</Alert> : showtimes.error ? <Alert tone="error">{showtimes.error}<Button variant="secondary" onClick={showtimes.reload}>Thử lại</Button></Alert> : !showtimes.data?.length ? <p>Chưa có suất chiếu mở bán.</p> : null}
          onDateChange={setDate} onFormatChange={setFormat}
          onSelect={id => { location.hash = `/booking/${movieId}?showtime=${id}`; }} onContinue={() => setStep(2)}/>}
        {step === 2 && <Card className="booking-panel"><div className="booking-section-heading"><h2>Chọn ghế của bạn</h2><span className="live-status">{live}</span></div><p>{held.length}/{totalCount} ghế đã chọn · {map?.roomName} · {map?.formatCode}</p>{!map ? <><Alert>Đang tải sơ đồ ghế…</Alert><Button variant="secondary" onClick={() => void refresh()}>Tải lại sơ đồ</Button></> : <><CountsEditor counts={counts} setCounts={setCounts} allowsChild={map.allowsChild} disabled={busy || expired} /><div className="seat-legend"><span><i className="regular"/>Regular</span><span><i className="vip"/>VIP</span><span><i className="mine"/>Đang chọn</span><span><i className="unavailable"/>Đang giữ / đã bán</span></div><div className="seatmap-scroll" data-testid="seatmap"><div className="cinema-screen-label">MÀN HÌNH</div><div className="seat-grid">{[...map.seats].sort((a,b) => a.rowLetter.localeCompare(b.rowLetter) || a.seatNumber - b.seatNumber).map(seat => { const mine = held.some(item => item.seatId === seat.id); const unavailable = !mine && seat.state !== 'Available'; const status = mine ? 'Đang chọn' : seat.state === 'Sold' ? 'Đã bán' : seat.state === 'Held' ? 'Đang giữ' : 'Trống'; return <button key={seat.id} data-testid={`seat-${seat.code}`} className={`seat ${seat.tier.toLowerCase()} ${mine ? 'mine' : ''} ${unavailable ? 'unavailable' : ''}`} aria-label={`Ghế ${seat.code}, ${seat.tier}, ${status}`} aria-pressed={mine} disabled={busy || expired || !map.isOpenForSale || unavailable || (!mine && (totalCount < 1 || totalCount > 20))} onClick={() => selectSeat(seat.id)}>{seat.code}{seat.state === 'Sold' && <span className="seat-mark" aria-hidden="true">×</span>}</button>; })}</div></div><div className="booking-actions"><Button variant="secondary" disabled={busy} onClick={() => setStep(1)}>← Chọn suất khác</Button><Button disabled={busy || expired || totalCount < 1 || totalCount > 20 || held.length !== totalCount || !session} onClick={() => setStep(3)}>Tiếp tục: gán loại vé</Button></div></> }</Card>}
        {step === 3 && <Card className="booking-panel"><h2>Gán loại vé cho từng ghế</h2><p>Số lượng từng loại cần khớp với lựa chọn trước đó.</p><CountsEditor counts={counts} setCounts={setCounts} allowsChild={map?.allowsChild ?? false} disabled={busy || expired}/><div className="assignment-list">{held.map(seat => <label className="assignment-row" key={seat.seatId}><span><strong>{seat.code}</strong> · {seat.tier}</span><select aria-label={`Loại vé ghế ${seat.code}`} value={assignmentDraft[seat.seatId] ?? seat.customerType} disabled={busy || expired} onChange={event => setAssignmentDraft({ ...assignmentDraft, [seat.seatId]: event.target.value as CustomerType })}>{customerTypes.map(type => <option value={type} key={type} disabled={type === 'Child' && !map?.allowsChild}>{typeLabels[type]}{type === 'Child' && !map?.allowsChild ? ' (không được phép)' : ''}</option>)}</select></label>)}</div>{session && <FoodPicker cart={session.cart ?? []} disabled={busy || expired} onChange={changeFood}/>} {session?.requiresCartChange && <Alert tone="error">Cần bỏ hoặc đổi món ngừng bán trước khi xem báo giá.</Alert>}{!assignmentsMatch && <Alert>Số lượng loại vé chưa khớp. Kiểm tra số vé và loại của từng ghế.</Alert>}<div className="booking-actions"><Button variant="secondary" onClick={() => setStep(2)} disabled={busy}>← Chọn ghế</Button><Button disabled={busy || expired || !assignmentsMatch || held.length !== totalCount || session?.requiresCartChange} onClick={loadQuote}>Xem báo giá</Button></div></Card>}
        {(step === 4 || step === 5) && quote && <Card className="booking-panel"><h2>{step === 4 ? 'Kiểm tra báo giá' : 'Thanh toán'}</h2><Alert>Không chuyển tiền thật. Hệ thống chưa kết nối ngân hàng hoặc cổng thanh toán.</Alert><div className="promotion-summary">{quote.promotion ? <p>Khuyến mãi: <strong>{quote.promotion.name}</strong> · giảm {quote.promotion.discountPercent}% tiền vé trước làm tròn.</p> : <p>Suất chiếu này không áp dụng khuyến mãi.</p>}</div><div className="quote-lines">{quote.items.map(item => <div className="quote-line" key={item.seatId}><div><strong>{item.code} · {typeLabels[item.customerType]}</strong><small>{money(item.basePrice)} + phụ thu {money(item.surcharges)} · hệ số {item.factor} · giảm {item.discountPercent}%</small></div><strong>{money(item.amount)}</strong></div>)}</div><div className="quote-line"><span>Tổng tiền vé</span><strong>{money(quote.ticketTotal)}</strong></div>{quote.foodItems.map(item => <div className="quote-line" key={item.itemId}><div><strong>{item.name} × {item.quantity}</strong><small>{item.categoryName} · {money(item.unitPrice)}/món</small></div><strong>{money(item.amount)}</strong></div>)}<div className="quote-line"><span>Tổng F&B</span><strong>{money(quote.foodTotal)}</strong></div><div className="quote-total"><span>Tổng thanh toán</span><strong>{money(quote.total)}</strong></div>{step === 5 && <dl className="demo-payment-info"><div><dt>Khách hàng</dt><dd>{session?.customer.fullName}<br/>{session?.customer.email}</dd></div><div><dt>Phương thức</dt><dd>Trực tuyến</dd></div><div><dt>Mã giao dịch</dt><dd>{session?.transactionCode}</dd></div><div><dt>Hết hạn lúc</dt><dd>{showtimeLabel(quote.expiresAtUtc)} (UTC+7)</dd></div></dl>}<div className="booking-actions"><Button variant="secondary" disabled={busy} onClick={() => setStep(3)}>← Sửa vé / món</Button>{step === 4 ? <Button disabled={busy || expired} onClick={() => setStep(5)}>Đến thanh toán</Button> : <Button loading={busy} disabled={expired} onClick={() => pay('Success')}>Xác nhận thanh toán</Button>}</div></Card>}
        {special && <div className="special-ticket-warning" role="note">{specialWarning}</div>}
      </div>{step === 1 ? <BookingSummary movie={movie.data} selected={selectedShowtime} ticketCount={totalCount}
        seats={selectedShowtime ? held.map(item => item.code).join(', ') : ''} total={selectedShowtime && quote ? money(quote.total) : undefined}>
        {session && <Button variant="secondary" disabled={busy} onClick={abandon}>Bỏ phiên và chọn lại</Button>}
        {expired && <Alert tone="error">Đã hết hạn. Server sẽ từ chối thanh toán và nhả ghế.</Alert>}
      </BookingSummary> : <aside><Card className="booking-summary"><span className="catalog-eyebrow">LỰA CHỌN CỦA BẠN</span><h2>{map?.movieTitle ?? movie.data?.title}</h2>{map && <><p>{showtimeLabel(map.startsAtUtc)} (UTC+7)</p><div className="booking-chips"><Chip>{map.formatCode}</Chip><Chip>{map.ageRatingCode}</Chip></div><p>{map.roomName}</p></>}<dl><div><dt>Số vé</dt><dd>{totalCount}</dd></div><div><dt>Ghế đang chọn</dt><dd>{held.map(item => item.code).join(', ') || 'Chưa chọn'}</dd></div><div><dt>Tổng báo giá</dt><dd>{quote ? money(quote.total) : 'Chưa xác nhận'}</dd></div></dl>{session && <Button variant="secondary" disabled={busy} onClick={abandon}>Bỏ phiên và chọn lại</Button>}{expired && <Alert tone="error">Đã hết hạn. Server sẽ từ chối thanh toán và nhả ghế.</Alert>}<small>Giá và tình trạng ghế được xác nhận bởi server.</small></Card></aside>}</div>
    </>}
  </main><footer>© {currentYear} Precine<span>HỆ THỐNG RẠP PHIM</span></footer></div>;
}

function CountsEditor({ counts, setCounts, allowsChild, disabled }: { counts: Counts; setCounts: (value: Counts) => void; allowsChild: boolean; disabled: boolean }) {
  return <fieldset className="ticket-counts" disabled={disabled}><legend>Số lượng vé theo đối tượng (tối đa 20)</legend>{customerTypes.filter(type => type !== 'Child' || allowsChild || counts.Child > 0).map(type => <label key={type}><span>{typeLabels[type]}{type === 'Child' && !allowsChild ? ' — cần đổi loại' : ''}</span><input aria-label={`Số vé ${typeLabels[type]}`} type="number" min="0" max="20" value={counts[type]} onChange={event => { const value = Number(event.target.value); if (Number.isInteger(value) && value >= 0 && value <= 20) setCounts({ ...counts, [type]: value }); }}/></label>)}{countTotal(counts) > 20 && <p className="field-error">Mỗi giao dịch tối đa 20 vé.</p>}</fieldset>;
}
