import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { environment } from '../../../environments/environment';
import { AiChatResponse, AiChatService, AiChatTurn } from './ai-chat.service';

describe('AiChatService', () => {
  let service: AiChatService;
  let httpMock: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [AiChatService, provideHttpClient(), provideHttpClientTesting()],
    });

    service = TestBed.inject(AiChatService);
    httpMock = TestBed.inject(HttpTestingController);
  });

  afterEach(() => httpMock.verify());

  it('posts the message and only the latest 8 history turns to /api/ai/chat', () => {
    const history: AiChatTurn[] = Array.from({ length: 10 }, (_, index) => ({
      role: index % 2 === 0 ? 'user' : 'assistant',
      content: `turn-${index}`,
    }));
    const response: AiChatResponse = {
      reply: 'Answer',
      usedFallback: true,
      provider: 'local',
      model: 'rule-based',
      notice: 'Fallback notice',
      suggestions: ['Next question'],
    };

    let actual: AiChatResponse | undefined;
    service.chat('How do I make a sale?', history).subscribe((value) => (actual = value));

    const req = httpMock.expectOne(`${environment.apiUrl}/api/ai/chat`);
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      message: 'How do I make a sale?',
      history: history.slice(-8),
    });

    req.flush(response);
    expect(actual).toEqual(response);
  });
});
