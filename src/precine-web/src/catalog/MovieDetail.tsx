import { Card, Chip } from '../components/ui';
import { LoadError, Loading } from './States';
import { Poster } from './MovieCard';
import { dateLabel, useResource } from './api';
import type { Movie, Showtime } from './api';
const ageMeaning: Record<string, string> = { P: 'Phổ biến đến mọi độ tuổi', K: 'Dưới 13 tuổi xem cùng cha, mẹ hoặc người giám hộ', T13: 'Dành cho khán giả từ 13 tuổi', T16: 'Dành cho khán giả từ 16 tuổi', T18: 'Dành cho khán giả từ 18 tuổi' };
function timeLabel(value: string) { return new Date(value).toLocaleTimeString('vi-VN', { hour: '2-digit', minute: '2-digit', timeZone: 'Asia/Ho_Chi_Minh' }); }
function showDate(value: string) { return new Date(value).toLocaleDateString('vi-VN', { weekday: 'short', day: '2-digit', month: '2-digit', year: 'numeric', timeZone: 'Asia/Ho_Chi_Minh' }); }
export function MovieDetail({ id }: {
    id: number;
}) {
    const movie = useResource<Movie>(`/api/v1/catalog/movies/${id}`);
    const showtimes = useResource<Showtime[]>(`/api/v1/catalog/movies/${id}/showtimes`);
    if (movie.loading)
        return <Loading text="Đang tải chi tiết phim…"/>;
    if (movie.error)
        return <><a className="button button-link back-link" href="#/movies">← Danh sách phim</a><LoadError error={movie.error} retry={movie.reload}/></>;
    if (!movie.data)
        return null;
    const data = movie.data;
    return <><a className="button button-link back-link" href="#/movies">← Danh sách phim</a><section className="detail-hero" aria-labelledby="movie-title"><div className="detail-backdrop" aria-hidden="true"><Poster key={data.posterPath} movie={data} decorative/></div><div className="detail-hero-inner"><div className="detail-poster"><Poster key={data.posterPath} movie={data}/></div><div className="detail-heading"><span className="catalog-eyebrow">PRECINE · THÔNG TIN PHIM</span><h1 id="movie-title">{data.title}</h1><div className="detail-tags"><Chip>{data.ageRatingCode}</Chip><Chip>{data.durationMinutes} phút</Chip>{data.formats.map(format => <Chip key={format}>{format}</Chip>)}</div><p className="age-description">{ageMeaning[data.ageRatingCode] ?? data.ageRatingCode}</p><p>{data.genres.map(genre => genre.name).join(' · ')}</p><dl className="movie-facts"><div><dt>Đạo diễn</dt><dd>{data.director || 'Chưa cập nhật'}</dd></div><div><dt>Diễn viên</dt><dd>{data.cast || 'Chưa cập nhật'}</dd></div><div><dt>Khởi chiếu</dt><dd>{dateLabel(data.startDate)}</dd></div><div><dt>Kết thúc chiếu</dt><dd>{dateLabel(data.endDate)}</dd></div><div><dt>Giá vé cơ sở</dt><dd>{data.basePrice.toLocaleString('vi-VN')}đ <small>Chưa gồm phụ thu / hệ số</small></dd></div></dl><a className="button button-primary detail-cta" href={`#/booking/${id}${showtimes.data?.[0] ? `?showtime=${showtimes.data[0].id}` : ''}`}>Xem lịch chiếu</a></div></div></section><div className="detail-content"><section aria-labelledby="story-title"><span className="catalog-eyebrow">CÂU CHUYỆN TRÊN MÀN ẢNH</span><h2 id="story-title">Nội dung phim</h2><p className="movie-description">{data.description || 'Nội dung phim đang được cập nhật.'}</p></section><section id="movie-showtimes" aria-labelledby="showtimes-title"><div className="section-heading"><div><span className="catalog-eyebrow">HẸN GẶP BẠN TẠI PRECINE</span><h2 id="showtimes-title">Lịch chiếu mở bán</h2></div></div><p className="schedule-note">Giờ Việt Nam (UTC+7). Các suất chưa mở bán không hiển thị trong danh sách này.</p>{showtimes.loading ? <Loading text="Đang tải lịch chiếu…"/> : showtimes.error ? <LoadError error={showtimes.error} retry={showtimes.reload}/> : showtimes.data?.length ? <div className="showtime-grid">{showtimes.data.map(showtime => <Card key={showtime.id} className="showtime-card"><span className="showtime-date">{showDate(showtime.startsAtUtc)}</span><strong>{timeLabel(showtime.startsAtUtc)} <small>– {timeLabel(showtime.endsAtUtc)}</small></strong><div><Chip>{showtime.formatCode}</Chip><span>{showtime.roomName}</span></div><a className="button button-secondary" href={`#/booking/${id}?showtime=${showtime.id}&step=seats`}>Chọn ghế</a></Card>)}</div> : <p className="empty-message">Chưa có suất chiếu đang mở bán cho phim này.</p>}<p className="schedule-note">Đăng nhập để chọn ghế và đặt vé.</p></section></div></>;
}
