import type { ReactNode } from 'react';
import type { Movie, Showtime } from '../catalog/api';
import { Button, Chip } from '../components/ui';
import './showtime-step.css';

const timeZone = 'Asia/Ho_Chi_Minh';
function dateText(value: string, options: Intl.DateTimeFormatOptions) {
  return new Intl.DateTimeFormat('vi-VN', { timeZone, ...options }).format(new Date(value));
}
function weekday(value: string) {
  const label = dateText(value, { weekday: 'long' });
  return label.charAt(0).toLocaleUpperCase('vi-VN') + label.slice(1);
}
const time = (value: string) => dateText(value, { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' });
function calendarDate(value: string, includeYear = false) {
  return new Intl.DateTimeFormat('vi-VN', { timeZone, day: '2-digit', month: '2-digit', year: includeYear ? 'numeric' : undefined })
    .formatToParts(new Date(value)).filter(part => ['day', 'month', 'year'].includes(part.type)).map(part => part.value).join('/');
}
const dayInstant = (day: string) => `${day}T00:00:00+07:00`;

function DatePicker({ dates, selectedDate, onDateChange }: {
  dates: string[]; selectedDate: string | undefined; onDateChange: (day: string) => void;
}) {
  return <div><h3 className="showtime-step__label">NGÀY CHIẾU</h3><div className="showtime-step__dates" role="group" aria-label="Ngày chiếu">
    {dates.map(day => <Button key={day} variant="secondary" className="showtime-step__date" aria-pressed={day === selectedDate} onClick={() => onDateChange(day)}>
      <span>{weekday(dayInstant(day))}</span><strong>{dateText(dayInstant(day), { day: '2-digit' })}</strong>
      <span>Th{dateText(dayInstant(day), { month: 'numeric' })} · {dateText(dayInstant(day), { year: 'numeric' })}</span>
    </Button>)}
  </div></div>;
}

function FormatFilter({ formats, format, onFormatChange }: {
  formats: string[]; format: string; onFormatChange: (format: string) => void;
}) {
  return <div><h3 className="showtime-step__label">ĐỊNH DẠNG</h3><div className="showtime-step__formats" role="group" aria-label="Định dạng phim">
    {['', ...formats].map(value => <Button key={value} variant="secondary" className="showtime-step__format" aria-pressed={value === format} onClick={() => onFormatChange(value)}>{value || 'Tất cả'}</Button>)}
  </div></div>;
}

function ShowtimeList({ showtimes, selected, onSelect }: {
  showtimes: Showtime[]; selected: Showtime | undefined; onSelect: (id: number) => void;
}) {
  return <div className="showtime-step__showtimes">
    {showtimes.length ? showtimes.map(item => <Button key={item.id} variant="secondary" className="showtime-step__showtime" aria-pressed={selected?.id === item.id} onClick={() => onSelect(item.id)}>
      <strong className="showtime-step__time">{time(item.startsAtUtc)}</strong>
      <span className="showtime-step__room">{item.roomName}<Chip>{item.formatCode}</Chip></span>
      {selected?.id === item.id && <span className="showtime-step__check" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.5"><path d="m6 12 4 4 8-8"/></svg></span>}
    </Button>) : <p role="status">Không có suất chiếu phù hợp</p>}
  </div>;
}

interface ShowtimeStepProps {
  dates: string[];
  selectedDate: string | undefined;
  formats: string[];
  format: string;
  showtimes: Showtime[];
  selected: Showtime | undefined;
  canContinue: boolean;
  status: ReactNode;
  onDateChange: (day: string) => void;
  onFormatChange: (format: string) => void;
  onSelect: (id: number) => void;
  onContinue: () => void;
}

export function ShowtimeStep(props: ShowtimeStepProps) {
  const { selected } = props;
  return <section className="showtime-step__card" aria-labelledby="showtime-step-title">
    <div className="showtime-step__body"><h2 id="showtime-step-title">Chọn ngày và suất chiếu</h2>
      {props.status || <>
        <DatePicker dates={props.dates} selectedDate={props.selectedDate} onDateChange={props.onDateChange}/>
        <FormatFilter formats={props.formats} format={props.format} onFormatChange={props.onFormatChange}/>
        <div><h3 className="showtime-step__label">SUẤT CHIẾU NGÀY {props.selectedDate ? calendarDate(dayInstant(props.selectedDate)) : ''}</h3>
          <ShowtimeList showtimes={props.showtimes} selected={selected} onSelect={props.onSelect}/></div>
      </>}
    </div>
    <div className="showtime-step__footer"><div><span>Suất đã chọn</span><strong>{selected ? `${time(selected.startsAtUtc)} · ${weekday(selected.startsAtUtc)} ${calendarDate(selected.startsAtUtc)} · ${selected.roomName} · ${selected.formatCode}` : 'Chưa chọn suất'}</strong></div>
      <Button className="showtime-step__continue" disabled={!props.canContinue} onClick={props.onContinue}>Tiếp tục: chọn ghế<svg aria-hidden="true" width="20" height="20" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2"><path d="M4 12h16m-6-6 6 6-6 6"/></svg></Button>
    </div>
  </section>;
}

export function BookingSummary({ movie, selected, ticketCount, seats, total, children }: {
  movie: Movie | undefined; selected: Showtime | undefined; ticketCount: number; seats: string; total: string | undefined; children?: ReactNode;
}) {
  return <aside className="showtime-step__summary" aria-labelledby="showtime-summary-title">
    <span className="showtime-step__eyebrow">LỰA CHỌN CỦA BẠN</span>
    <h2 id="showtime-summary-title">{movie?.title}{movie?.ageRatingCode && <Chip>{movie.ageRatingCode}</Chip>}</h2>
    <dl>
      <div><dt>Suất chiếu</dt><dd>{selected ? `${time(selected.startsAtUtc)} · ${calendarDate(selected.startsAtUtc, true)}` : 'Chưa chọn suất'}</dd></div>
      <div><dt>Phòng · Định dạng</dt><dd>{selected ? `${selected.roomName} · ${selected.formatCode}` : 'Chưa chọn'}</dd></div>
      <div><dt>Số vé</dt><dd>{ticketCount}</dd></div>
      <div><dt>Ghế đang chọn</dt><dd className={!seats ? 'showtime-step__muted' : undefined}>{seats || 'Chưa chọn'}</dd></div>
      <div><dt>Tổng báo giá</dt><dd className={!total ? 'showtime-step__muted' : undefined}>{total || 'Chưa xác nhận'}</dd></div>
    </dl>
    {children}<small>Giá và tình trạng ghế được xác nhận bởi server.</small>
  </aside>;
}
