import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { environment } from '../../../environments/environment';

export interface AiChatTurn {
  role: 'user' | 'assistant';
  content: string;
}

export interface AiChatResponse {
  reply: string;
  usedFallback: boolean;
  provider: string;
  model: string;
  /** "ai" | "database" | "role-guide" — where the grounding for this answer came from. */
  answerSource?: string;
  notice?: string | null;
  suggestions: string[];
}

/**
 * Thin client for POST /api/ai/chat. Kept out of the NSwag client so the AI
 * feature can evolve without regenerating the whole API surface.
 */
@Injectable({ providedIn: 'root' })
export class AiChatService {
  private http = inject(HttpClient);

  chat(message: string, history: AiChatTurn[]): Observable<AiChatResponse> {
    return this.http.post<AiChatResponse>(`${environment.apiUrl}/api/ai/chat`, {
      message,
      history: history.slice(-8),
    });
  }
}
