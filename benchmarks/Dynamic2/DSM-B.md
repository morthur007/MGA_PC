# Alternativa B — análise, sem implementação

## Degenerescência

No modelo pontual, R e V do planeta se repetem após T=mP, m em {1,2}. A nave do cone original faz uma revolução nesse intervalo. Para 0<f<1, K(fT,X0)=Xd. Pela composição do fluxo de Kepler, K((1−f)T,Xd)=X0. Logo a velocidade de Xd já satisfaz Lambert até R. No ramo que contém o arco original o salto de velocidade é zero para todo f. A derivada do impulso em relação a f também é nula nessa família. A fração é não identificável no limite. Outra solução de Lambert pode custar combustível mesmo com o mesmo ponto final. Isso não demonstra ganho no ramo original.

## Parametrização

Sejam u=|vinf de entrada|, h=V/|V|, e1 a projeção normalizada de vinf sobre o plano perpendicular a h e e2=h×e1. Quando a projeção degenera, transportar a base da solução anterior ou escolher um eixo auxiliar independente. Usar a convenção de Cone para φ físico, coordenada salva menos π+0,001.

    a*=a_planeta m^(2/3)
    cos α0 = [μ(2/|R|−1/a*)−|V|²−u²]/(2|V|u)
    α=α0+δα
    w=u [cos α h + sin α (cos φ e1 + sin φ e2)]
    X0=(R,V+w)

O módulo de w continua u. A variação de energia solar em relação ao cone é |V|u(cos α−cos α0). Uma variação de α pode mudar o período osculante. Um cone real exige |cos α0|≤1. Fora disso usar α absoluto como outro sistema de coordenadas para investigar recuperação. Nunca recortar o cosseno e declarar um cone balístico existente. Nos polos a coordenada φ perde posto.

Verificar a deflexão dos dois encontros separadamente, com θ=ângulo(vinf−,vinf+) e rp=μ_corpo/u² (1/sin(θ/2)−1) entre o mínimo seguro e a SOI. No segundo encontro usar o u local obtido de Lambert. Não impor o mesmo u entre encontros separados pela queima.

## SOI finita e fechamento

Com L pernas e k a primeira passagem do par, recomputar as hipérboles locais a cada resíduo. Seja a a saída real de k em t_out e b a entrada real de k+1 em t_in. Para D=t_in−t_out>0, propagar Xd=K(fD,a). Resolver Lambert de Xd.R a b.R em (1−f)D. O DSM é VL0−Xd.V. Exigir VL1=b.V. Manter o controle de raio central, encontros incidentais nos dois subarcos, sentido e número de voltas. Verificar por propagação e cobrar a norma integral do salto. A razão designa o reencontro após m períodos planetários, com uma volta da nave e correções de SOI. Uma órbita única com período constante deixa de existir.

Para fixar a convenção de tempo, escolher τ[k+1]−τ[k]=mP+δ*, com δ* conhecido da solução balística finita (100 z[6L] em Close). Nos casos sem solução anterior, começar com δ*=0. As durações locais de saída e entrada variam naturalmente dentro de D. Esta é uma família restrita. Se δ* for livre será necessária uma condição física independente ou uma variável externa adicional. Não impor a equação de período original.

Para (φ,δα,f) fixos, com a primeira época de encontro fixada como em Close, o sistema original tem 6L+L incógnitas. Retirar a variável de coast curto e a correção de separação agora fixada. Sobram 6L assíntotas escalares e L−2 correções de duração, total 7L−2. As equações são 6(L−1) nos arcos convencionais, L−1 continuidades de velocidade escalar nos flybys, duas coordenadas de direção da assíntota de saída de k e três componentes VL1−b.V. Total 7L−2. A direção pode ser imposta por projeções tangentes com verificação de hemisfério. A posição de chegada já é imposta por Lambert. O impulso é derivado. Não somar três incógnitas de impulso. Para cinco pernas são 33 equações em 33 incógnitas. Contagem quadrada não demonstra posto pleno. Testar posto e condicionamento antes de confiar na continuação.

## Limite balístico

Na SOI finita o cone pontual em geral não contém a solução corrigida. Extrair α*,φ* da saída assintótica já fechada, na base local do encontro, e guardar o deslocamento α*−α0*. Usar α=α0+(α*−α0*)+δα com o azimute corrigido. Em δα=0, φ=φ* e δ* original, o estado fechado é solução para todo f regular. O ramo de Lambert deve reproduzir ambas as velocidades do segundo subarco propagado. Registrar sentido, número de revoluções e lado da solução e seguir por continuidade, sem copiar o índice do Lambert de uma volta inteira. Se o ramo for regular e o Jacobiano inversível, a continuidade implica DSM→0. Em colinearidade, mudança de ramo ou perda de posto, testar outra fração ou usar tiro direto. No zero exato manter a balística sem nó. Não usar o zero como único ponto inicial para estimar sensibilidade a f.

## Portão futuro

Testar os dois lados de δα→0 para 1:1 e 2:1, várias frações, chegadas inclinadas, conjunção e oposição. Comparar estados nos dois limites de SOI, raio mínimo, tempo, Δv e ramo com o replay aprovado. Reproduzir no solver do jogo antes de permitir publicação. Sem ajuste de tolerâncias.
