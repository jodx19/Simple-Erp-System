import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  HostListener,
  ViewChild,
  inject,
  signal,
} from '@angular/core';
import { CommonModule } from '@angular/common';
import { MatIconModule } from '@angular/material/icon';
import { MatButtonModule } from '@angular/material/button';
import { AiChatResponse, AiChatService, AiChatTurn } from '../../core/services/ai-chat.service';

interface ChatMessage extends AiChatTurn {
  fallback?: boolean;
  source?: string;
}

const STARTER_SUGGESTIONS = [
  'Which products are low on stock?',
  'How do I ring up a sale in POS?',
  'How can you help me?',
];

@Component({
  selector: 'app-ai-chat-widget',
  standalone: true,
  imports: [CommonModule, MatIconModule, MatButtonModule],
  templateUrl: './ai-chat-widget.component.html',
  styleUrl: './ai-chat-widget.component.scss',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class AiChatWidgetComponent {
  private ai = inject(AiChatService);

  @ViewChild('scrollAnchor') private scrollAnchor?: ElementRef<HTMLDivElement>;
  @ViewChild('composer') private composer?: ElementRef<HTMLTextAreaElement>;

  readonly isOpen = signal(false);
  readonly isSending = signal(false);
  readonly draft = signal('');
  readonly messages = signal<ChatMessage[]>([]);
  readonly suggestions = signal<string[]>(STARTER_SUGGESTIONS);
  readonly notice = signal<string | null>(null);
  readonly error = signal<string | null>(null);

  @HostListener('document:keydown.escape')
  onEscape(): void {
    if (this.isOpen()) this.close();
  }

  toggle(): void {
    if (this.isOpen()) {
      this.close();
      return;
    }

    this.isOpen.set(true);
    this.error.set(null);
    queueMicrotask(() => this.composer?.nativeElement.focus());
    this.scrollToBottom();
  }

  close(): void {
    this.isOpen.set(false);
  }

  useSuggestion(text: string): void {
    this.draft.set(text);
    this.send();
  }

  onDraftInput(event: Event): void {
    this.draft.set((event.target as HTMLTextAreaElement).value);
  }

  onKeydown(event: KeyboardEvent): void {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      this.send();
    }
  }

  send(): void {
    const text = this.draft().trim();
    if (!text || this.isSending()) return;

    // History is captured before appending the new turn: the API appends it itself.
    const history = this.toHistory();

    this.error.set(null);
    this.messages.update((list) => [...list, { role: 'user', content: text }]);
    this.draft.set('');
    this.isSending.set(true);
    this.scrollToBottom();

    this.ai.chat(text, history).subscribe({
      next: (response) => {
        this.applyResponse(response);
        this.isSending.set(false);
        this.scrollToBottom();
      },
      error: (err) => {
        this.isSending.set(false);
        this.error.set(this.describeError(err));
        this.scrollToBottom();
      },
    });
  }

  private applyResponse(response: AiChatResponse): void {
    this.messages.update((list) => [
      ...list,
      {
        role: 'assistant',
        content: response.reply,
        fallback: response.usedFallback,
        source: response.answerSource,
      },
    ]);

    if (response.suggestions?.length) {
      this.suggestions.set(response.suggestions.slice(0, 4));
    }

    this.notice.set(response.usedFallback ? response.notice ?? 'Answered from the ERP database.' : null);
  }

  /**
   * The model is asked for plain text, but providers occasionally emit **bold**
   * anyway; escape the text first, then allow only the two safe conversions.
   */
  formatReply(text: string): string {
    const escaped = text
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;');

    return escaped
      .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
      .replace(/`([^`]+)`/g, '<code>$1</code>');
  }

  private toHistory(): AiChatTurn[] {
    return this.messages()
      .filter((m) => m.content.trim().length > 0)
      .slice(-8)
      .map((m) => ({ role: m.role, content: m.content }));
  }

  private describeError(err: any): string {
    if (err?.status === 0) return 'Cannot reach the assistant. Check your connection and try again.';
    if (err?.status === 429) return 'The assistant is busy right now. Please try again in a moment.';
    if (err?.status === 401) return 'Your session expired. Please sign in again.';
    return (
      err?.error?.detail ||
      err?.error?.message ||
      'The assistant could not answer right now. Please try again.'
    );
  }

  private scrollToBottom(): void {
    setTimeout(() => this.scrollAnchor?.nativeElement.scrollIntoView({ block: 'end' }), 0);
  }
}
