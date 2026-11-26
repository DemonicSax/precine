import { useEffect, useState } from 'react';
import type { FormEvent } from 'react';
import './App.css';
import { Alert, Button, Card, Chip, InputField } from './components/ui';
import { SiteHeader } from './components/SiteHeader';
type Screen = 'login' | 'register' | 'recover' | 'reset' | 'profile' | 'change';
type Customer = {
    id: number;
    email: string;
    fullName: string;
};
type Challenge = {
    challengeId: string;
    demoCode: string;
    expiresAtUtc: string;
};
const currentYear = new Date().getFullYear();
const messages: Record<string, string> = { INVALID_CREDENTIALS: 'Email hoặc mật khẩu không đúng.', EMAIL_EXISTS: 'Email đã được đăng ký.', OLD_PASSWORD_INVALID: 'Mật khẩu hiện tại không đúng.', RESET_INVALID: 'Mã không đúng, đã dùng hoặc hết hạn.', VALIDATION_ERROR: 'Kiểm tra thông tin nhập. Mật khẩu mới cần 8–128 ký tự.', IDENTITY_CHANGED: 'Tài khoản đã thay đổi. Vui lòng đăng nhập lại.', DEMO_DISABLED: 'Chức năng khôi phục mật khẩu hiện không khả dụng.' };
export default function AccountApp() {
    const [screen, setScreen] = useState<Screen>('login');
    const [token, setToken] = useState(() => sessionStorage.getItem('precine.customer.token') ?? '');
    const [customer, setCustomer] = useState<Customer | null>(null);
    const [challenge, setChallenge] = useState<Challenge | null>(null);
    const [busy, setBusy] = useState(false);
    const [notice, setNotice] = useState('');
    const [error, setError] = useState('');
    const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
    const [restoring, setRestoring] = useState(!!token);
    function clearSession() { setRestoring(false); sessionStorage.removeItem('precine.customer.token'); setToken(''); setCustomer(null); setScreen('login'); }
    async function request<T>(path: string, body?: unknown, bearer = ''): Promise<T> {
        const response = await fetch(`/api/v1/auth/${path}`, { method: body === undefined ? 'GET' : 'POST', headers: { ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}), ...(bearer ? { Authorization: `Bearer ${bearer}` } : {}) }, body: body === undefined ? undefined : JSON.stringify(body) });
        if (!response.ok) {
            if (response.status === 401 && bearer) {
                clearSession();
                throw new Error('Phiên đăng nhập hết hạn. Vui lòng đăng nhập lại.');
            }
            const problem = await response.json().catch(() => ({})) as {
                code?: string;
                title?: string;
            };
            if (response.status === 429)
                throw new Error(`Thao tác quá nhanh. Thử lại sau ${response.headers.get('Retry-After') ?? '60'} giây.`);
            throw new Error(messages[problem.code ?? problem.title ?? ''] ?? 'Không thể thực hiện yêu cầu. Vui lòng thử lại.');
        }
        return response.status === 204 ? undefined as T : await response.json() as T;
    }
    useEffect(() => {
        if (!token)
            return;
        let active = true;
        fetch('/api/v1/auth/customers/me', { headers: { Authorization: `Bearer ${token}` } }).then(async (response) => {
            if (!active)
                return;
            if (response.status === 401) {
                clearSession();
                setError('Phiên đăng nhập hết hạn. Vui lòng đăng nhập lại.');
                return;
            }
            if (!response.ok)
                throw new Error('Không thể tải tài khoản.');
            const account = await response.json() as Customer;
            if (active) {
                setCustomer(account);
                setScreen('profile');
                setRestoring(false);
            }
        }).catch(() => { if (active) {
            clearSession();
            setError('Không thể kết nối hệ thống. Vui lòng thử lại.');
        } });
        return () => { active = false; };
    }, [token]);
    function navigate(next: Screen) { if (busy || restoring)
        return; setFieldErrors({}); setScreen(next); setError(''); setNotice(''); if (next !== 'reset')
        setChallenge(null); }
    async function submit(event: FormEvent<HTMLFormElement>) {
        event.preventDefault();
        if (busy || restoring)
            return;
        const formElement = event.currentTarget;
        const errors: Record<string, string> = {};
        for (const input of Array.from(formElement.querySelectorAll('input'))) {
            if (!input.validity.valid)
                errors[input.name] = input.validity.valueMissing ? 'Vui lòng nhập thông tin này.' : input.type === 'email' ? 'Nhập địa chỉ email hợp lệ.' : input.name === 'code' ? 'Mã xác nhận cần đúng 6 chữ số.' : 'Mật khẩu cần 8–128 ký tự.';
            if (input.value && input.minLength > 0 && input.value.length < input.minLength)
                errors[input.name] = input.name === 'code' ? 'Mã xác nhận cần đúng 6 chữ số.' : 'Mật khẩu cần 8–128 ký tự.';
        }
        const fields = new FormData(formElement);
        const expected = String(fields.get(screen === 'register' ? 'password' : 'newPassword') ?? '');
        if (fields.has('confirm') && fields.get('confirm') !== expected)
            errors.confirm = 'Hai mật khẩu chưa khớp.';
        setFieldErrors(errors);
        if (Object.keys(errors).length) {
            setError('Kiểm tra thông tin nhập.');
            formElement.querySelector<HTMLInputElement>(`[name="${Object.keys(errors)[0]}"]`)?.focus();
            return;
        }
        setBusy(true);
        setError('');
        setNotice('');
        const form = new FormData(event.currentTarget);
        const value = (name: string) => String(form.get(name) ?? '');
        try {
            if (screen === 'login') {
                const result = await request<{
                    accessToken: string;
                }>('customers/login', { email: value('email'), password: value('password') });
                setRestoring(true);
                sessionStorage.setItem('precine.customer.token', result.accessToken);
                const returnRoute = new URLSearchParams(location.hash.split('?')[1] ?? '').get('return') ?? '';
                location.hash = /^\/booking\/\d+(?:\?showtime=\d+)?$/.test(returnRoute) ? returnRoute : '/';
            }
            else if (screen === 'register') {
                if (value('password') !== value('confirm'))
                    throw new Error('Hai mật khẩu chưa khớp.');
                await request('customers/register', { email: value('email'), fullName: value('fullName'), password: value('password') });
                setScreen('login');
                setNotice('Đăng ký thành công. Vui lòng đăng nhập.');
            }
            else if (screen === 'recover') {
                setChallenge(await request<Challenge>('customers/password-reset-challenges', { email: value('email') }));
                setScreen('reset');
            }
            else if (screen === 'reset' || screen === 'change') {
                if (value('newPassword') !== value('confirm'))
                    throw new Error('Hai mật khẩu chưa khớp.');
                if (screen === 'reset') {
                    if (!challenge)
                        throw new Error('Vui lòng yêu cầu mã mới.');
                    await request('customers/reset-password', { challengeId: challenge.challengeId, code: value('code'), newPassword: value('newPassword') });
                }
                else
                    await request('customers/change-password', { oldPassword: value('oldPassword'), newPassword: value('newPassword') }, token);
                clearSession();
                setChallenge(null);
                setNotice('Đã cập nhật mật khẩu. Vui lòng đăng nhập lại.');
            }
        }
        catch (cause) {
            setError(cause instanceof TypeError ? 'Không thể kết nối hệ thống. Kiểm tra API và thử lại.' : cause instanceof Error ? cause.message : 'Có lỗi xảy ra.');
        }
        finally {
            setBusy(false);
        }
    }
    async function logout() {
        if (busy || restoring)
            return;
        setBusy(true);
        setError('');
        try {
            await request('logout', {}, token);
            clearSession();
            setNotice('Đã đăng xuất.');
        }
        catch (cause) {
            setError(cause instanceof TypeError ? 'Chưa thể đăng xuất trên hệ thống. Vui lòng thử lại khi kết nối ổn định.' : cause instanceof Error ? cause.message : 'Đăng xuất thất bại.');
        }
        finally {
            setBusy(false);
        }
    }
    const requestedReturn = new URLSearchParams(location.hash.split('?')[1] ?? '').get('return') ?? '';
    const bookingReturn = /^\/booking\/\d+(\?showtime=\d+(&sale=[0-9a-f-]{36})?)?$/i.test(requestedReturn) ? requestedReturn : '';
    const titles: Record<Screen, string> = { login: 'Chào mừng trở lại.', register: 'Bắt đầu với Precine.', recover: 'Tìm lại tài khoản.', reset: 'Đặt mật khẩu mới.', profile: 'Tài khoản của bạn.', change: 'Đổi mật khẩu.' };
    const passwordField = (name: string, label: string, isNew = false) => <InputField label={label} error={fieldErrors[name]} name={name} type="password" required minLength={isNew ? 8 : undefined} maxLength={128} autoComplete={isNew ? 'new-password' : 'current-password'} placeholder={isNew ? 'Từ 8 đến 128 ký tự' : 'Nhập mật khẩu'}/>;
    return <div className="page"><SiteHeader active="account" />
    <main><section className="hero" aria-label="Giới thiệu Precine"><Chip>KHÔNG GIAN ĐIỆN ẢNH CỦA BẠN</Chip><h1>Mỗi câu chuyện.<br />Một trải nghiệm<br />{' '}<em>đáng nhớ.</em></h1><p>Hẹn gặp bạn tại Precine.<br />Không gian dành cho những người yêu điện ảnh.</p><div className="cinema-art" aria-hidden="true"><div className="cinema-screen">PRECINE</div><div className="seat-row">{Array.from({ length: 7 }, (_, i) => <span key={i}/>)}</div><div className="seat-row second">{Array.from({ length: 8 }, (_, i) => <span key={i}/>)}</div></div><div className="hero-bottom"><span>01 / MEMBER SPACE</span><span>2D · 3D · IMAX</span></div></section>
    <section aria-labelledby="form-title"><Card className="account-panel"><div className="panel-top">PRECINE MEMBERS <span>●</span></div><h2 id="form-title">{titles[screen]}</h2><p className="subtitle">{screen === 'profile' ? 'Thông tin và bảo mật tài khoản của bạn.' : screen === 'recover' ? 'Nhập email đã dùng khi đăng ký.' : screen === 'reset' ? 'Nhập mã khôi phục và mật khẩu mới.' : screen === 'change' ? 'Xác nhận mật khẩu hiện tại để tiếp tục.' : 'Một tài khoản cho hành trình điện ảnh của bạn.'}</p>
    {error && <Alert tone="error">{error}</Alert>}{notice && <Alert tone="success">{notice}</Alert>}
    {restoring ? <Alert>Đang khôi phục phiên đăng nhập…</Alert> : <>
    {screen === 'profile' && customer ? <div className="profile"><div className="avatar" aria-hidden="true">{customer.fullName.slice(0, 1).toUpperCase()}</div><h3>{customer.fullName}</h3>{bookingReturn && <a className="button button-primary" href={`#${bookingReturn}`}>Tiếp tục đặt vé</a>}<dl><dt>Email</dt><dd>{customer.email}</dd><dt>Mã khách hàng</dt><dd>#{customer.id}</dd></dl><Button variant="primary" disabled={busy} onClick={() => navigate('change')}>Đổi mật khẩu <span>↗</span></Button><Button variant="secondary" disabled={busy} onClick={logout}>{busy ? 'Đang xử lý…' : 'Đăng xuất'}</Button></div> : <form key={screen} onSubmit={submit} noValidate aria-busy={busy}><fieldset disabled={busy}>
    {screen === 'register' && <InputField label="Họ và tên" error={fieldErrors.fullName} name="fullName" required maxLength={200} autoComplete="name" placeholder="Nguyễn Minh Anh"/>}
    {(screen === 'login' || screen === 'register' || screen === 'recover') && <InputField label="Email" error={fieldErrors.email} name="email" type="email" required maxLength={254} autoComplete="email" placeholder="ban@example.com"/>}
    {screen === 'login' && passwordField('password', 'Mật khẩu')}
    {screen === 'register' && <>{passwordField('password', 'Mật khẩu', true)}{passwordField('confirm', 'Xác nhận mật khẩu', true)}</>}
    {screen === 'change' && passwordField('oldPassword', 'Mật khẩu hiện tại')}
    {screen === 'reset' && challenge && <><div className="demo-code" role="status"><span>Mã khôi phục</span><strong>{challenge.demoCode}</strong><small>Có hiệu lực đến {new Date(challenge.expiresAtUtc).toLocaleTimeString('vi-VN')}. Chỉ dùng một lần trong 5 phút. Mã được hiển thị tại đây.</small></div><InputField label="Mã xác nhận" error={fieldErrors.code} name="code" required inputMode="numeric" pattern="[0-9]{6}" minLength={6} maxLength={6} autoComplete="one-time-code" placeholder="6 chữ số"/></>}
    {(screen === 'reset' || screen === 'change') && <>{passwordField('newPassword', 'Mật khẩu mới', true)}{passwordField('confirm', 'Xác nhận mật khẩu mới', true)}</>}
    {screen === 'login' && <Button type="button" variant="link" className="forgot" onClick={() => navigate('recover')}>Quên mật khẩu?</Button>}
    <Button type="submit" variant="primary" loading={busy}>{busy ? 'Đang xử lý…' : screen === 'login' ? 'Đăng nhập' : screen === 'register' ? 'Tạo tài khoản' : screen === 'recover' ? 'Lấy mã khôi phục' : 'Xác nhận mật khẩu'}<span aria-hidden="true">↗</span></Button></fieldset>
    <div className="switch-screen">{screen === 'login' ? <>Chưa có tài khoản? <Button type="button" disabled={busy} variant="link" onClick={() => navigate('register')}>Đăng ký ngay</Button></> : <Button type="button" disabled={busy} variant="link" onClick={() => navigate(screen === 'change' ? 'profile' : 'login')}>← {screen === 'change' ? 'Về tài khoản' : 'Về đăng nhập'}</Button>}</div></form>}</>}
    <div className="panel-foot">◇ Tài khoản dành riêng cho khách hàng Precine.</div></Card></section></main><footer>© {currentYear} Precine<span>HỆ THỐNG RẠP PHIM</span></footer></div>;
}
