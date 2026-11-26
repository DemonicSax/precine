import { useEffect, useState } from 'react';
import AccountApp from './AccountApp';
import { CatalogApp } from './catalog/CatalogApp';
import { HistoryApp } from './booking/HistoryApp';
import { BookingApp } from './booking/BookingApp';
import './catalog/catalog.css';
export default function App() {
    const [route, setRoute] = useState(() => location.hash.slice(1) || '/');
    useEffect(() => {
        function change() { setRoute(location.hash.slice(1) || '/'); window.scrollTo(0, 0); }
        window.addEventListener('hashchange', change);
        return () => window.removeEventListener('hashchange', change);
    }, []);
    const [path, query = ''] = route.split('?');
    const history = /^\/history(?:\/([0-9a-f-]{36}))?$/.exec(path);
    const booking = /^\/booking\/(\d+)$/.exec(path);
    const showtimeId = Number(new URLSearchParams(query).get('showtime') ?? 0);
    const startAtSeats = new URLSearchParams(query).get('step') === 'seats';
    const requestedSale = new URLSearchParams(query).get('sale') ?? '';
    const saleId = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(requestedSale) ? requestedSale : '';
    return history ? <HistoryApp key={history[1] ?? 'list'} saleId={history[1] ?? ''}/> : path === '/account' ? <AccountApp /> : booking ? <BookingApp key={`${booking[1]}:${showtimeId}:${saleId || 'booking'}:${startAtSeats}`} startAtSeats={startAtSeats} movieId={Number(booking[1])} showtimeId={Number.isSafeInteger(showtimeId) && showtimeId > 0 ? showtimeId : 0} saleId={saleId}/> : <CatalogApp route={route}/>;
}
