import { useEffect, useId, useRef } from 'react';
import type { ButtonHTMLAttributes, InputHTMLAttributes, ReactNode } from 'react';
export function Button({ variant = 'primary', loading = false, children, disabled, className = '', type = 'button', ...props }: ButtonHTMLAttributes<HTMLButtonElement> & {
    variant?: 'primary' | 'secondary' | 'link';
    loading?: boolean;
}) {
    return <button type={type} className={`button button-${variant} ${className}`} disabled={disabled || loading} aria-busy={loading || undefined} {...props}>{children}</button>;
}
export function InputField({ label, error, hint, ...props }: InputHTMLAttributes<HTMLInputElement> & {
    label: string;
    error?: string;
    hint?: string;
}) {
    const generated = useId();
    const id = props.id ?? generated;
    const description = [props['aria-describedby'], hint && `${id}-hint`, error && `${id}-error`].filter(Boolean).join(' ') || undefined;
    return <div className="field"><label htmlFor={id}>{label}</label><input {...props} id={id} aria-invalid={!!error} aria-describedby={description}/>{hint && <span className="field-hint" id={`${id}-hint`}>{hint}</span>}{error && <span className="field-error" id={`${id}-error`}>{error}</span>}</div>;
}
export function Alert({ children, tone = 'info' }: {
    children: ReactNode;
    tone?: 'error' | 'success' | 'info';
}) {
    return <div className={`alert alert-${tone}`} role={tone === 'error' ? 'alert' : 'status'}><span aria-hidden="true">{tone === 'error' ? '!' : tone === 'success' ? '✓' : 'i'}</span><div>{children}</div></div>;
}
export function Card({ children, className = '' }: {
    children: ReactNode;
    className?: string;
}) { return <div className={`card ${className}`}>{children}</div>; }
export function Chip({ children }: {
    children: ReactNode;
}) { return <span className="chip">{children}</span>; }
/** Native dialog owns focus trapping and Escape; closing restores the invoking control. */
export function Dialog({ open, title, children, onClose }: {
    open: boolean;
    title: string;
    children: ReactNode;
    onClose: () => void;
}) {
    const ref = useRef<HTMLDialogElement>(null);
    const titleId = useId();
    useEffect(() => {
        const dialog = ref.current;
        if (!dialog || !open)
            return;
        const previous = document.activeElement instanceof HTMLElement ? document.activeElement : null;
        dialog.showModal();
        return () => { dialog.close(); previous?.focus(); };
    }, [open]);
    return <dialog ref={ref} className="dialog" aria-labelledby={titleId} onCancel={event => { event.preventDefault(); onClose(); }}><div className="dialog-heading"><h2 id={titleId}>{title}</h2><Button variant="secondary" onClick={onClose} aria-label="Đóng hộp thoại">×</Button></div>{children}</dialog>;
}
