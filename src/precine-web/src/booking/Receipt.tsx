import { useEffect, useState } from 'react';
import { Alert, Card } from '../components/ui';
import { money, showtimeLabel, typeLabels } from './api';
import type { Sale } from './api';

export function Receipt({ sale, purchased = false }: { sale: Sale; purchased?: boolean }) {
  const [now, setNow] = useState(() => Date.now());
  useEffect(() => { const interval = window.setInterval(() => setNow(Date.now()), 1000); return () => window.clearInterval(interval); }, []);
  return <section className="receipt" data-testid="receipt" aria-labelledby="receipt-title"><Alert tone="success">{purchased ? 'Giao dịch đã thanh toán. Thông tin dưới đây được lưu tại lúc mua.' : 'Xác nhận thanh toán thành công. Ghế đã được bán và vé đã được tạo.'}</Alert><h2 id="receipt-title">Vé điện tử của bạn</h2><p>Mã giao dịch: {sale.transactionCode}</p><p>{sale.customer.fullName} · {sale.customer.email}</p><p>{showtimeLabel(sale.completedAtUtc)} (UTC+7) · {sale.paymentMethod} · {money(sale.total)}</p><div className="receipt-breakdown"><p>Tiền vé: <strong>{money(sale.ticketTotal)}</strong> · F&B: <strong>{money(sale.foodTotal)}</strong></p>{sale.promotion && <p>Khuyến mãi lúc mua: {sale.promotion.name} · {sale.promotion.discountPercent}% tiền vé</p>}{sale.foodItems.length > 0 && <section aria-labelledby="receipt-food-title" data-testid="receipt-food"><h3 id="receipt-food-title">Món đi kèm đã mua</h3>{sale.foodItems.map(item => <div className="quote-line" key={item.itemId}><div><strong>{item.name} × {item.quantity}</strong><p>{item.categoryName} · {item.description}</p><small>{money(item.unitPrice)}/món</small></div><strong>{money(item.amount)}</strong></div>)}</section>}</div><div className="receipt-tickets">{sale.tickets.map(ticket => <Card className="electronic-ticket" key={ticket.id}><div className="ticket-brand">PRECINE <span>VÉ ĐIỆN TỬ</span></div><h3>{ticket.movieTitle}</h3><p>{showtimeLabel(ticket.startsAtUtc)} (UTC+7)</p><div className="ticket-seat"><strong>{ticket.seatCode}</strong><span>{ticket.roomName}<br/>{ticket.formatCode} · {ticket.seatTier}</span></div><p>{typeLabels[ticket.customerType]} · {ticket.ageRatingCode} · {money(ticket.amount)}</p><div className="ticket-code"><span>Mã vé</span><strong>{ticket.ticketCode}</strong></div><SymbolicQr ticketCode={ticket.ticketCode}/><small>Vé {now <= Date.parse(ticket.endsAtUtc) ? 'Còn hiệu lực' : 'Hết hạn'} · Không đổi, hủy hoặc hoàn tiền.</small></Card>)}</div><div className="booking-actions"><a className="button button-primary" href="#/movies">Xem phim khác</a><a className="button button-secondary" href="#/history">Lịch sử đặt vé</a></div></section>;
}

function SymbolicQr({ ticketCode }: { ticketCode: string }) {
  const seed = [...ticketCode].reduce((value, char) => ((value * 31) ^ char.charCodeAt(0)) >>> 0, 17);
  const cells = Array.from({ length: 21 * 21 }, (_, index) => ({ x: index % 21, y: Math.floor(index / 21) })).filter(({ x, y }) => {
    if ((x < 8 && y < 8) || (x >= 13 && y < 8) || (x < 8 && y >= 13)) return false;
    return ((seed ^ Math.imul(x + 1, 73856093) ^ Math.imul(y + 1, 19349663)) >>> ((x + y) % 16)) % 2 === 0;
  });
  return <figure className="symbolic-qr"><svg viewBox="-2 -2 25 25" role="img" aria-label={`QR tượng trưng của vé ${ticketCode}`}><rect x="-2" y="-2" width="25" height="25" fill="white"/>{[[0, 0], [14, 0], [0, 14]].map(([x, y]) => <g key={`${x}:${y}`}><rect x={x} y={y} width="7" height="7" fill="#0f172a"/><rect x={x + 1} y={y + 1} width="5" height="5" fill="white"/><rect x={x + 2} y={y + 2} width="3" height="3" fill="#0f172a"/></g>)}{cells.map(({x, y}) => <rect key={`${x}:${y}`} x={x} y={y} width="1" height="1" fill="#0f172a"/>)}</svg><figcaption>QR tượng trưng — không dùng soát vé</figcaption></figure>;
}
