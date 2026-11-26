import { Alert, Button } from '../components/ui';
export function Loading({ text = 'Đang tải phim…' }: {
    text?: string;
}) { return <div className="catalog-loading" role="status"><span className="loading-ring" aria-hidden="true"/>{text}</div>; }
export function LoadError({ error, retry }: {
    error: string;
    retry: () => void;
}) { return <div className="catalog-error"><Alert tone="error">{error}</Alert><Button variant="secondary" onClick={retry}>Thử lại</Button></div>; }
