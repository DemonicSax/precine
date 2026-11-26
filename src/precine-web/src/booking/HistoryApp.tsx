import { useEffect, useRef, useState } from 'react';
import { SiteHeader } from '../components/SiteHeader';
import { Alert, Button, Card } from '../components/ui';
import { bookingRequest, money, showtimeLabel } from './api';
import type { Sale, SalePage } from './api';
import { Receipt } from './Receipt';
import './booking.css';

export function HistoryApp({ saleId }: { saleId: string }) {
  const token = sessionStorage.getItem('precine.customer.token') ?? '';
  const [page, setPage] = useState(1);
  const [retry, setRetry] = useState(0);
  const key = `${saleId}:${page}:${retry}`;
  const [result, setResult] = useState<{ key: string; data?: SalePage; sale?: Sale; error?: string }>({ key: '' });
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => { heading.current?.focus(); }, [saleId]);
  useEffect(() => {
    if (!token) return;
    let active = true;
    const load = saleId ? bookingRequest<Sale>(`sales/${saleId}`, token).then(sale => ({ key, sale })) : bookingRequest<SalePage>(`sales?page=${page}&pageSize=10`, token).then(data => ({ key, data }));
    void load.then(next => { if (active) setResult(next); }).catch(cause => { if (active) setResult({ key, error: cause instanceof TypeError ? 'Không thể kết nối hệ thống. Kiểm tra kết nối và thử lại.' : cause instanceof Error ? cause.message : 'Không thể tải lịch sử.' }); });
    return () => { active = false; };
  }, [key, token, saleId, page]);
  const current = result.key === key ? result : null;
  const data = current?.data;
  return <div className="page catalog-page"><SiteHeader active="history"/><main className="catalog-main history-main">
    <span className="catalog-eyebrow">PRECINE · VÉ CỦA BẠN</span><h1 tabIndex={-1} ref={heading}>{saleId ? 'Chi tiết giao dịch' : 'Lịch sử đặt vé'}</h1><p>Vé và món đi kèm được lưu theo thông tin lúc thanh toán.</p>
    {!token ? <Card className="booking-gate"><h2>Đăng nhập để xem vé đã mua</h2><a className="button button-primary" href={`#/account?return=${encodeURIComponent(saleId ? `/history/${saleId}` : '/history')}`}>Đăng nhập</a></Card> : !current ? <Alert>Đang tải {saleId ? 'giao dịch' : 'lịch sử'}…</Alert> : current.error ? <Alert tone="error">{current.error}<Button variant="secondary" onClick={() => setRetry(value => value + 1)}>Thử tải lại</Button></Alert> : current.sale ? <><a className="button button-link" href="#/history">← Tất cả giao dịch</a><Receipt sale={current.sale} purchased/></> : data && <>
      {data.items.length === 0 ? <Card className="booking-gate" ><h2>Chưa có giao dịch</h2><p>Các vé đã thanh toán thành công sẽ xuất hiện ở đây.</p><a className="button button-primary" href="#/movies">Chọn phim</a></Card> : <div className="history-list" data-testid="history-list">{data.items.map(sale => <article className="card history-card" key={sale.id}><div><span className="catalog-eyebrow">{sale.transactionCode}</span><h2>{sale.tickets[0]?.movieTitle}</h2><p>{showtimeLabel(sale.tickets[0]?.startsAtUtc ?? sale.completedAtUtc)} (UTC+7) · {sale.tickets[0]?.roomName}</p><p>Ghế: {sale.tickets.map(ticket => ticket.seatCode).join(', ')}</p><p>Thanh toán {showtimeLabel(sale.completedAtUtc)} · {sale.channel === 'Online' ? 'Online' : 'Tại quầy'}</p></div><div className="history-card-summary"><strong>{money(sale.total)}</strong><span>{sale.tickets.length} vé · {sale.foodItems.reduce((sum, item) => sum + item.quantity, 0)} món</span><a className="button button-secondary" href={`#/history/${sale.id}`} aria-label={`Xem giao dịch ${sale.transactionCode}`}>Xem vé & món</a></div></article>)}</div>}
      {data.totalCount > 0 && <nav className="history-pagination" aria-label="Phân trang lịch sử"><Button variant="secondary" disabled={page === 1} onClick={() => { setPage(value => value - 1); heading.current?.focus(); }}>Trang trước</Button><span role="status">Trang {data.page}/{Math.max(1, Math.ceil(data.totalCount / data.pageSize))} · {data.totalCount} giao dịch</span><Button variant="secondary" disabled={page * data.pageSize >= data.totalCount} onClick={() => { setPage(value => value + 1); heading.current?.focus(); }}>Trang sau</Button></nav>}
    </>}
  </main><footer>PRECINE</footer></div>;
}
