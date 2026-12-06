-- =============================================================================
-- Clean-Room Starter Academic Dictionary Entries
-- Target DB: dictionary-db
-- =============================================================================

BEGIN;

INSERT INTO dictionary ("WordNorm", "Word", "Pos", "Data", "ImportedAt")
SELECT v.word_norm, v.word, v.pos, v.data::jsonb, NOW()
FROM (VALUES
  (
    'mitigate',
    'mitigate',
    'verb',
    '{"word":"mitigate","pos":"verb","sounds":[{"ipa":"/ˈmɪt.ɪ.ɡeɪt/","tags":["UK"]},{"ipa":"/ˈmɪt̬.ə.ɡeɪt/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"giảm nhẹ"},{"code":"vi","lang":"Vietnamese","word":"làm dịu bớt"}],"senses":[{"id":"1","glosses":["To make something less severe, harmful, or painful."],"examples":[{"text":"Coastal wetlands help mitigate the impact of seasonal flooding."}]}]}'
  ),
  (
    'ubiquitous',
    'ubiquitous',
    'adjective',
    '{"word":"ubiquitous","pos":"adjective","sounds":[{"ipa":"/juːˈbɪk.wɪ.təs/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"phổ biến khắp nơi"}],"senses":[{"id":"1","glosses":["Present, appearing, or found everywhere."],"examples":[{"text":"Smartphones have become ubiquitous in urban classrooms."}]}]}'
  ),
  (
    'resilient',
    'resilient',
    'adjective',
    '{"word":"resilient","pos":"adjective","sounds":[{"ipa":"/rɪˈzɪl.i.ənt/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"kiên cường"},{"code":"vi","lang":"Vietnamese","word":"có khả năng phục hồi nhanh"}],"senses":[{"id":"1","glosses":["Able to withstand or recover quickly from difficult conditions."],"examples":[{"text":"Decentralized power grids are more resilient during extreme weather."}]}]}'
  ),
  (
    'exacerbate',
    'exacerbate',
    'verb',
    '{"word":"exacerbate","pos":"verb","sounds":[{"ipa":"/ɪɡˈzæs.ə.beɪt/","tags":["UK"]},{"ipa":"/ɪɡˈzæs.ɚ.beɪt/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"làm trầm trọng thêm"}],"senses":[{"id":"1","glosses":["To make a problem, bad situation, or negative feeling worse."],"examples":[{"text":"Unplanned urban sprawl can exacerbate traffic congestion."}]}]}'
  ),
  (
    'study',
    'study',
    'verb',
    '{"word":"study","pos":"verb","sounds":[{"ipa":"/ˈstʌd.i/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"học tập"},{"code":"vi","lang":"Vietnamese","word":"nghiên cứu"}],"senses":[{"id":"1","glosses":["To devote time and attention to acquiring knowledge on an academic subject."],"examples":[{"text":"Students study academic vocabulary before taking the IELTS exam."}]}]}'
  ),
  (
    'hello',
    'hello',
    'interjection',
    '{"word":"hello","pos":"interjection","sounds":[{"ipa":"/həˈləʊ/","tags":["UK"]},{"ipa":"/həˈloʊ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"xin chào"}],"senses":[{"id":"1","glosses":["Used as a greeting or to begin a conversation."],"examples":[{"text":"Hello, welcome to the speaking practice session."}]}]}'
  ),
  (
    'learn',
    'learn',
    'verb',
    '{"word":"learn","pos":"verb","sounds":[{"ipa":"/lɜːn/","tags":["UK"]},{"ipa":"/lɝːn/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"học"},{"code":"vi","lang":"Vietnamese","word":"tiếp thu"}],"senses":[{"id":"1","glosses":["To gain or acquire knowledge of or skill in something by study or experience."],"examples":[{"text":"Learners can learn new collocations through spaced repetition."}]}]}'
  ),
  (
    'english',
    'English',
    'noun',
    '{"word":"English","pos":"noun","sounds":[{"ipa":"/ˈɪŋ.ɡlɪʃ/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"tiếng Anh"}],"senses":[{"id":"1","glosses":["The West Germanic language of England, widely used internationally in education and commerce."],"examples":[{"text":"Academic English requires precise hedging and formal register."}]}]}'
  ),
  (
    'practice',
    'practice',
    'noun',
    '{"word":"practice","pos":"noun","sounds":[{"ipa":"/ˈpræk.tɪs/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"luyện tập"},{"code":"vi","lang":"Vietnamese","word":"thực hành"}],"senses":[{"id":"1","glosses":["Repeated exercise in or performance of an activity or skill so as to acquire or maintain proficiency."],"examples":[{"text":"Daily speaking practice builds fluency and confidence."}]}]}'
  ),
  (
    'book',
    'book',
    'noun',
    '{"word":"book","pos":"noun","sounds":[{"ipa":"/bʊk/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sách"},{"code":"vi","lang":"Vietnamese","word":"quyển sách"}],"senses":[{"id":"1","glosses":["A written or printed work consisting of pages glued or sewn together along one side and bound in covers."],"examples":[{"text":"She borrowed a reference book on urban architecture from the library."}]}]}'
  ),
  (
    'write',
    'write',
    'verb',
    '{"word":"write","pos":"verb","sounds":[{"ipa":"/raɪt/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"viết"}],"senses":[{"id":"1","glosses":["To mark letters, words, or symbols on a surface or compose text to express ideas."],"examples":[{"text":"Candidates must write at least 250 words for IELTS Task 2."}]}]}'
  ),
  (
    'speak',
    'speak',
    'verb',
    '{"word":"speak","pos":"verb","sounds":[{"ipa":"/spiːk/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nói"},{"code":"vi","lang":"Vietnamese","word":"phát biểu"}],"senses":[{"id":"1","glosses":["To say something in order to convey information, an opinion, or a feeling."],"examples":[{"text":"Try to speak clearly and extend your answers with relevant examples."}]}]}'
  ),
  (
    'battery',
    'battery',
    'noun',
    '{"word":"battery","pos":"noun","sounds":[{"ipa":"/ˈbæt.ər.i/","tags":["UK"]},{"ipa":"/ˈbæt̬.ɚ.i/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"pin"},{"code":"vi","lang":"Vietnamese","word":"ắc quy"}],"senses":[{"id":"1","glosses":["A device that stores chemical energy and converts it into electrical power."],"examples":[{"text":"Community battery banks help neighbourhoods stabilize peak electricity demand."}]}]}'
  ),
  (
    'batteries',
    'batteries',
    'noun',
    '{"word":"batteries","pos":"noun","sounds":[{"ipa":"/ˈbæt.ər.iz/","tags":["UK"]},{"ipa":"/ˈbæt̬.ɚ.iz/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nhiều viên pin"},{"code":"vi","lang":"Vietnamese","word":"hệ thống pin lưu trữ"}],"senses":[{"id":"1","glosses":["Plural of battery: devices that store electrical energy for later use."],"examples":[{"text":"Advances in lithium-iron-phosphate batteries have lowered storage costs."}]}]}'
  ),
  (
    'power',
    'power',
    'noun',
    '{"word":"power","pos":"noun","sounds":[{"ipa":"/paʊər/","tags":["UK"]},{"ipa":"/ˈpaʊ.ɚ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"điện năng"},{"code":"vi","lang":"Vietnamese","word":"năng lượng"},{"code":"vi","lang":"Vietnamese","word":"quyền lực"}],"senses":[{"id":"1","glosses":["Energy, especially electrical energy, supplied to operate machines, buildings, or systems."],"examples":[{"text":"Localized microgrids reduce transmission losses over long-distance power lines."}]}]}'
  ),
  (
    'modern',
    'modern',
    'adjective',
    '{"word":"modern","pos":"adjective","sounds":[{"ipa":"/ˈmɒd.ən/","tags":["UK"]},{"ipa":"/ˈmɑː.dɚn/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"hiện đại"},{"code":"vi","lang":"Vietnamese","word":"đương đại"}],"senses":[{"id":"1","glosses":["Relating to the present or recent times; using the latest technology, methods, or ideas."],"examples":[{"text":"Modern cities increasingly rely on decentralized electrical networks."}]}]}'
  ),
  (
    'energy',
    'energy',
    'noun',
    '{"word":"energy","pos":"noun","sounds":[{"ipa":"/ˈen.ə.dʒi/","tags":["UK"]},{"ipa":"/ˈen.ɚ.dʒi/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"năng lượng"}],"senses":[{"id":"1","glosses":["Power derived from physical or chemical resources to provide light, heat, or work."],"examples":[{"text":"Renewable energy sources require reliable storage to meet evening demand."}]}]}'
  ),
  (
    'water',
    'water',
    'noun',
    '{"word":"water","pos":"noun","sounds":[{"ipa":"/ˈwɔː.tər/","tags":["UK"]},{"ipa":"/ˈwɑː.t̬ɚ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nước"},{"code":"vi","lang":"Vietnamese","word":"nguồn nước"}],"senses":[{"id":"1","glosses":["A clear, colourless liquid essential for life, agriculture, and industry."],"examples":[{"text":"Efficient irrigation systems conserve freshwater in arid regions."}]}]}'
  ),
  (
    'sustainability',
    'sustainability',
    'noun',
    '{"word":"sustainability","pos":"noun","sounds":[{"ipa":"/səˌsteɪ.nəˈbɪl.ə.ti/","tags":["UK"]},{"ipa":"/səˌsteɪ.nəˈbɪl.ə.t̬i/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"tính bền vững"},{"code":"vi","lang":"Vietnamese","word":"sự phát triển bền vững"}],"senses":[{"id":"1","glosses":["The ability to maintain ecological balance and meet present needs without depleting future resources."],"examples":[{"text":"Urban planners now place environmental sustainability at the centre of transport design."}]}]}'
  ),
  (
    'sustainable',
    'sustainable',
    'adjective',
    '{"word":"sustainable","pos":"adjective","sounds":[{"ipa":"/səˈsteɪ.nə.bəl/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"bền vững"},{"code":"vi","lang":"Vietnamese","word":"có thể duy trì lâu dài"}],"senses":[{"id":"1","glosses":["Able to continue over a long period without causing environmental damage or exhausting resources."],"examples":[{"text":"Governments are funding sustainable public transit to reduce urban emissions."}]}]}'
  ),
  (
    'urban',
    'urban',
    'adjective',
    '{"word":"urban","pos":"adjective","sounds":[{"ipa":"/ˈɜː.bən/","tags":["UK"]},{"ipa":"/ˈɝː.bən/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"đô thị"},{"code":"vi","lang":"Vietnamese","word":"thuộc thành thị"}],"senses":[{"id":"1","glosses":["Relating to, situated in, or characteristic of a town or city."],"examples":[{"text":"Urban microgrids protect hospitals and transit hubs during extreme weather."}]}]}'
  ),
  (
    'microgrid',
    'microgrid',
    'noun',
    '{"word":"microgrid","pos":"noun","sounds":[{"ipa":"/ˈmaɪ.krəʊ.ɡrɪd/","tags":["UK"]},{"ipa":"/ˈmaɪ.kroʊ.ɡrɪd/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"lưới điện vi mô"},{"code":"vi","lang":"Vietnamese","word":"lưới điện cục bộ"}],"senses":[{"id":"1","glosses":["A localized electrical grid that can operate connected to the main grid or independently."],"examples":[{"text":"A campus microgrid keeps laboratories running even when regional power fails."}]}]}'
  ),
  (
    'microgrids',
    'microgrids',
    'noun',
    '{"word":"microgrids","pos":"noun","sounds":[{"ipa":"/ˈmaɪ.krəʊ.ɡrɪdz/","tags":["UK"]},{"ipa":"/ˈmaɪ.kroʊ.ɡrɪdz/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"các lưới điện vi mô"},{"code":"vi","lang":"Vietnamese","word":"hệ thống lưới điện cục bộ"}],"senses":[{"id":"1","glosses":["Plural of microgrid: self-contained local electricity networks capable of independent operation."],"examples":[{"text":"Modern cities increasingly rely on localized microgrids to strengthen energy security."}]}]}'
  ),
  (
    'grid',
    'grid',
    'noun',
    '{"word":"grid","pos":"noun","sounds":[{"ipa":"/ɡrɪd/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"lưới điện"},{"code":"vi","lang":"Vietnamese","word":"hệ thống mạng lưới"}],"senses":[{"id":"1","glosses":["A network of cables and substations used to distribute electricity across a region or country."],"examples":[{"text":"Rooftop solar panels can feed surplus electricity back into the national grid."}]}]}'
  ),
  (
    'community',
    'community',
    'noun',
    '{"word":"community","pos":"noun","sounds":[{"ipa":"/kəˈmjuː.nə.ti/","tags":["UK"]},{"ipa":"/kəˈmjuː.nə.t̬i/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"cộng đồng"}],"senses":[{"id":"1","glosses":["A group of people living in the same area or sharing common interests and goals."],"examples":[{"text":"Shared battery projects lower electricity bills across the local community."}]}]}'
  ),
  (
    'neighbourhood',
    'neighbourhood',
    'noun',
    '{"word":"neighbourhood","pos":"noun","sounds":[{"ipa":"/ˈneɪ.bə.hʊd/","tags":["UK"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"khu dân cư"},{"code":"vi","lang":"Vietnamese","word":"vùng lân cận"}],"senses":[{"id":"1","glosses":["British spelling of neighborhood: a district or community within a town or city."],"examples":[{"text":"Neighbourhood-scale storage has become economically viable for clinics and schools."}]}]}'
  ),
  (
    'neighborhood',
    'neighborhood',
    'noun',
    '{"word":"neighborhood","pos":"noun","sounds":[{"ipa":"/ˈneɪ.bɚ.hʊd/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"khu dân cư"},{"code":"vi","lang":"Vietnamese","word":"khu phố"}],"senses":[{"id":"1","glosses":["A residential district or local area within a town or city."],"examples":[{"text":"Green spaces help cool down dense urban neighborhoods in summer."}]}]}'
  ),
  (
    'demand',
    'demand',
    'noun',
    '{"word":"demand","pos":"noun","sounds":[{"ipa":"/dɪˈmɑːnd/","tags":["UK"]},{"ipa":"/dɪˈmænd/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nhu cầu"},{"code":"vi","lang":"Vietnamese","word":"yêu cầu"}],"senses":[{"id":"1","glosses":["The desire or need of consumers for a particular good, resource, or service."],"examples":[{"text":"Battery storage helps utilities stabilize peak demand during hot afternoons."}]}]}'
  ),
  (
    'outage',
    'outage',
    'noun',
    '{"word":"outage","pos":"noun","sounds":[{"ipa":"/ˈaʊ.tɪdʒ/","tags":["UK"]},{"ipa":"/ˈaʊ.t̬ɪdʒ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự cố mất điện"},{"code":"vi","lang":"Vietnamese","word":"gián đoạn cung cấp"}],"senses":[{"id":"1","glosses":["A period when an electricity supply or essential service is unexpectedly unavailable."],"examples":[{"text":"Backup generators prevented data loss during the three-hour power outage."}]}]}'
  ),
  (
    'outages',
    'outages',
    'noun',
    '{"word":"outages","pos":"noun","sounds":[{"ipa":"/ˈaʊ.tɪ.dʒɪz/","tags":["UK"]},{"ipa":"/ˈaʊ.t̬ɪ.dʒɪz/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"các đợt mất điện"},{"code":"vi","lang":"Vietnamese","word":"tình trạng gián đoạn"}],"senses":[{"id":"1","glosses":["Plural of outage: interruptions in the supply of electricity or another utility."],"examples":[{"text":"Microgrids can disconnect and run independently during regional outages."}]}]}'
  ),
  (
    'renewable',
    'renewable',
    'adjective',
    '{"word":"renewable","pos":"adjective","sounds":[{"ipa":"/rɪˈnjuː.ə.bəl/","tags":["UK"]},{"ipa":"/rɪˈnuː.ə.bəl/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"có thể tái tạo"}],"senses":[{"id":"1","glosses":["Capable of being naturally replenished on a human timescale, such as solar or wind energy."],"examples":[{"text":"Investment in renewable power has outpaced new coal plants worldwide."}]}]}'
  ),
  (
    'storage',
    'storage',
    'noun',
    '{"word":"storage","pos":"noun","sounds":[{"ipa":"/ˈstɔː.rɪdʒ/","tags":["UK"]},{"ipa":"/ˈstɔːr.ɪdʒ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"lưu trữ"},{"code":"vi","lang":"Vietnamese","word":"bảo quản"}],"senses":[{"id":"1","glosses":["The retention of energy, goods, or data so that it can be accessed when needed."],"examples":[{"text":"Affordable energy storage makes intermittent solar generation far more reliable."}]}]}'
  ),
  (
    'solar',
    'solar',
    'adjective',
    '{"word":"solar","pos":"adjective","sounds":[{"ipa":"/ˈsəʊ.lər/","tags":["UK"]},{"ipa":"/ˈsoʊ.lɚ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"thuộc năng lượng mặt trời"}],"senses":[{"id":"1","glosses":["Relating to or determined by the sun, especially electricity generated from sunlight."],"examples":[{"text":"Pairing rooftop solar arrays with batteries cuts daytime grid pressure."}]}]}'
  ),
  (
    'infrastructure',
    'infrastructure',
    'noun',
    '{"word":"infrastructure","pos":"noun","sounds":[{"ipa":"/ˈɪn.frəˌstrʌk.tʃər/","tags":["UK"]},{"ipa":"/ˈɪn.frəˌstrʌk.tʃɚ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"cơ sở hạ tầng"}],"senses":[{"id":"1","glosses":["The basic physical systems and facilities needed for a society or economy to operate, such as roads, power grids, and water supplies."],"examples":[{"text":"Upgrading aging transport infrastructure requires sustained public funding."}]}]}'
  ),
  (
    'efficiency',
    'efficiency',
    'noun',
    '{"word":"efficiency","pos":"noun","sounds":[{"ipa":"/ɪˈfɪʃ.ən.si/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"hiệu suất"},{"code":"vi","lang":"Vietnamese","word":"tính hiệu quả"}],"senses":[{"id":"1","glosses":["The ability to achieve maximum output with minimum wasted energy, time, or cost."],"examples":[{"text":"Building insulation improves thermal efficiency and lowers heating bills."}]}]}'
  ),
  (
    'network',
    'network',
    'noun',
    '{"word":"network","pos":"noun","sounds":[{"ipa":"/ˈnet.wɜːk/","tags":["UK"]},{"ipa":"/ˈnet.wɝːk/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"mạng lưới"},{"code":"vi","lang":"Vietnamese","word":"hệ thống liên kết"}],"senses":[{"id":"1","glosses":["An interconnected system of lines, routes, computers, or people working together."],"examples":[{"text":"An expanded rail network encourages commuters to leave private cars at home."}]}]}'
  ),
  (
    'peak',
    'peak',
    'noun',
    '{"word":"peak","pos":"noun","sounds":[{"ipa":"/piːk/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"đỉnh điểm"},{"code":"vi","lang":"Vietnamese","word":"mức cao nhất"}],"senses":[{"id":"1","glosses":["The highest point, level, or period of maximum activity or consumption."],"examples":[{"text":"Electricity tariffs are often higher during evening peak hours."}]}]}'
  ),
  (
    'local',
    'local',
    'adjective',
    '{"word":"local","pos":"adjective","sounds":[{"ipa":"/ˈləʊ.kəl/","tags":["UK"]},{"ipa":"/ˈloʊ.kəl/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"địa phương"},{"code":"vi","lang":"Vietnamese","word":"cục bộ"}],"senses":[{"id":"1","glosses":["Relating to a particular nearby area, neighbourhood, or community."],"examples":[{"text":"Kaldi shared his discovery of coffee berries with a local monastery."}]}]}'
  ),
  (
    'region',
    'region',
    'noun',
    '{"word":"region","pos":"noun","sounds":[{"ipa":"/ˈriː.dʒən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"khu vực"},{"code":"vi","lang":"Vietnamese","word":"vùng miền"}],"senses":[{"id":"1","glosses":["A large geographical area with distinct physical, economic, or cultural characteristics."],"examples":[{"text":"Coffee is cultivated in tropical regions across Africa, Asia, and Latin America."}]}]}'
  ),
  (
    'transmission',
    'transmission',
    'noun',
    '{"word":"transmission","pos":"noun","sounds":[{"ipa":"/trænzˈmɪʃ.ən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự truyền tải"},{"code":"vi","lang":"Vietnamese","word":"sự lan truyền"}],"senses":[{"id":"1","glosses":["The process of sending electrical power, signals, or information from one place to another."],"examples":[{"text":"Local generation reduces transmission losses along high-voltage power lines."}]}]}'
  ),
  (
    'viable',
    'viable',
    'adjective',
    '{"word":"viable","pos":"adjective","sounds":[{"ipa":"/ˈvaɪ.ə.bəl/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"khả thi"},{"code":"vi","lang":"Vietnamese","word":"có thể thực hiện được"}],"senses":[{"id":"1","glosses":["Capable of working successfully or being economically feasible in practice."],"examples":[{"text":"Falling cell prices have made neighbourhood battery storage economically viable."}]}]}'
  ),
  (
    'hubs',
    'hubs',
    'noun',
    '{"word":"hubs","pos":"noun","sounds":[{"ipa":"/hʌbz/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"trung tâm đầu mối"},{"code":"vi","lang":"Vietnamese","word":"nút giao thông trọng điểm"}],"senses":[{"id":"1","glosses":["Plural of hub: central points of activity, transport, or distribution."],"examples":[{"text":"Reliable backup power is vital for hospitals, campuses, and transit hubs."}]}]}'
  ),
  (
    'adoption',
    'adoption',
    'noun',
    '{"word":"adoption","pos":"noun","sounds":[{"ipa":"/əˈdɒp.ʃən/","tags":["UK"]},{"ipa":"/əˈdɑːp.ʃən/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự áp dụng"},{"code":"vi","lang":"Vietnamese","word":"việc chấp nhận rộng rãi"}],"senses":[{"id":"1","glosses":["The act of choosing to take up, implement, or follow a new technology, policy, or practice."],"examples":[{"text":"High upfront costs initially slowed the widespread adoption of electric vehicles."}]}]}'
  ),
  (
    'coffee',
    'coffee',
    'noun',
    '{"word":"coffee","pos":"noun","sounds":[{"ipa":"/ˈkɒf.i/","tags":["UK"]},{"ipa":"/ˈkɑː.fi/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"cà phê"}],"senses":[{"id":"1","glosses":["A hot or cold beverage brewed from the roasted and ground seeds of tropical coffee plants."],"examples":[{"text":"Coffee evolved from a regional Ethiopian crop into a global beverage."}]}]}'
  ),
  (
    'monastery',
    'monastery',
    'noun',
    '{"word":"monastery","pos":"noun","sounds":[{"ipa":"/ˈmɒn.ə.stər.i/","tags":["UK"]},{"ipa":"/ˈmɑː.nə.ster.i/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"tu viện"}],"senses":[{"id":"1","glosses":["A building or complex occupied by a community of monks living under religious vows."],"examples":[{"text":"Monks at a local monastery brewed coffee berries to stay awake during prayer."}]}]}'
  ),
  (
    'arabian',
    'Arabian',
    'adjective',
    '{"word":"Arabian","pos":"adjective","sounds":[{"ipa":"/əˈreɪ.bi.ən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"thuộc Ả Rập"}],"senses":[{"id":"1","glosses":["Relating to Arabia, the Arabian Peninsula, or its people and history."],"examples":[{"text":"Coffee spread from Ethiopia to the Arabian Peninsula before reaching Europe."}]}]}'
  ),
  (
    'blessing',
    'blessing',
    'noun',
    '{"word":"blessing","pos":"noun","sounds":[{"ipa":"/ˈbles.ɪŋ/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"lời chúc phúc"},{"code":"vi","lang":"Vietnamese","word":"sự chấp thuận"}],"senses":[{"id":"1","glosses":["Formal approval, support, or a religious expression of goodwill and protection."],"examples":[{"text":"After tasting coffee himself, the Pope reportedly gave the drink his blessing."}]}]}'
  ),
  (
    'colonies',
    'colonies',
    'noun',
    '{"word":"colonies","pos":"noun","sounds":[{"ipa":"/ˈkɒl.ə.niz/","tags":["UK"]},{"ipa":"/ˈkɑː.lə.niz/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"các thuộc địa"}],"senses":[{"id":"1","glosses":["Plural of colony: territories governed or settled by a distant ruling power."],"examples":[{"text":"European merchants established coffee plantations in their overseas colonies."}]}]}'
  ),
  (
    'colony',
    'colony',
    'noun',
    '{"word":"colony","pos":"noun","sounds":[{"ipa":"/ˈkɒl.ə.ni/","tags":["UK"]},{"ipa":"/ˈkɑː.lə.ni/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"thuộc địa"},{"code":"vi","lang":"Vietnamese","word":"đàn sinh vật"}],"senses":[{"id":"1","glosses":["A country or territory under the political control of another state, or a group of organisms living together."],"examples":[{"text":"Historical trade routes linked each overseas colony to European ports."}]}]}'
  ),
  (
    'brazil',
    'Brazil',
    'noun',
    '{"word":"Brazil","pos":"noun","sounds":[{"ipa":"/brəˈzɪl/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nước Brazil"}],"senses":[{"id":"1","glosses":["The largest country in South America, widely known as the world''s leading coffee producer."],"examples":[{"text":"Portuguese traders introduced coffee to Brazil in the eighteenth century."}]}]}'
  ),
  (
    'ethiopia',
    'Ethiopia',
    'noun',
    '{"word":"Ethiopia","pos":"noun","sounds":[{"ipa":"/ˌiː.θiˈəʊ.pi.ə/","tags":["UK"]},{"ipa":"/ˌiː.θiˈoʊ.pi.ə/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nước Ethiopia"}],"senses":[{"id":"1","glosses":["A landlocked country in the Horn of Africa regarded as the historical birthplace of coffee."],"examples":[{"text":"The earliest legends of coffee begin in the ancient highlands of Ethiopia."}]}]}'
  ),
  (
    'peninsula',
    'peninsula',
    'noun',
    '{"word":"peninsula","pos":"noun","sounds":[{"ipa":"/pəˈnɪn.sjʊ.lə/","tags":["UK"]},{"ipa":"/pəˈnɪn.sə.lə/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"bán đảo"}],"senses":[{"id":"1","glosses":["A piece of land almost entirely surrounded by water and projecting out into a sea or lake."],"examples":[{"text":"Mocha became a thriving port on the southwestern coast of the Arabian Peninsula."}]}]}'
  ),
  (
    'trade',
    'trade',
    'noun',
    '{"word":"trade","pos":"noun","sounds":[{"ipa":"/treɪd/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"thương mại"},{"code":"vi","lang":"Vietnamese","word":"buôn bán"}],"senses":[{"id":"1","glosses":["The activity of buying, selling, or exchanging goods and services between people or countries."],"examples":[{"text":"Maritime trade connected Middle Eastern ports with European markets."}]}]}'
  ),
  (
    'merchant',
    'merchant',
    'noun',
    '{"word":"merchant","pos":"noun","sounds":[{"ipa":"/ˈmɜː.tʃənt/","tags":["UK"]},{"ipa":"/ˈmɝː.tʃənt/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"thương nhân"},{"code":"vi","lang":"Vietnamese","word":"nhà buôn"}],"senses":[{"id":"1","glosses":["A person or company involved in wholesale commerce, especially importing and exporting goods."],"examples":[{"text":"A Venetian merchant could earn substantial profits from rare spices and coffee beans."}]}]}'
  ),
  (
    'cultivation',
    'cultivation',
    'noun',
    '{"word":"cultivation","pos":"noun","sounds":[{"ipa":"/ˌkʌl.tɪˈveɪ.ʃən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự canh tác"},{"code":"vi","lang":"Vietnamese","word":"việc trồng trọt"}],"senses":[{"id":"1","glosses":["The preparation and use of land for growing crops or plants."],"examples":[{"text":"The global spread of coffee cultivation accelerated during the eighteenth century."}]}]}'
  ),
  (
    'phenomenon',
    'phenomenon',
    'noun',
    '{"word":"phenomenon","pos":"noun","sounds":[{"ipa":"/fəˈnɒm.ɪ.nən/","tags":["UK"]},{"ipa":"/fəˈnɑː.mə.nɑːn/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"hiện tượng"}],"senses":[{"id":"1","glosses":["A remarkable fact, trend, or event observed in nature or society."],"examples":[{"text":"Specialty café culture has become a truly global phenomenon."}]}]}'
  ),
  (
    'suspicion',
    'suspicion',
    'noun',
    '{"word":"suspicion","pos":"noun","sounds":[{"ipa":"/səˈspɪʃ.ən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự nghi ngờ"},{"code":"vi","lang":"Vietnamese","word":"sự hoài nghi"}],"senses":[{"id":"1","glosses":["A feeling of cautious distrust or doubt about something unfamiliar or unproven."],"examples":[{"text":"Initially, some seventeenth-century Europeans viewed coffee with suspicion."}]}]}'
  ),
  (
    'library',
    'library',
    'noun',
    '{"word":"library","pos":"noun","sounds":[{"ipa":"/ˈlaɪ.brər.i/","tags":["UK"]},{"ipa":"/ˈlaɪ.brer.i/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"thư viện"}],"senses":[{"id":"1","glosses":["A building or room containing collections of books, journals, and digital resources for study or borrowing."],"examples":[{"text":"The central library provides quiet study rooms for university students."}]}]}'
  ),
  (
    'borrow',
    'borrow',
    'verb',
    '{"word":"borrow","pos":"verb","sounds":[{"ipa":"/ˈbɒr.əʊ/","tags":["UK"]},{"ipa":"/ˈbɑːr.oʊ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"mượn"},{"code":"vi","lang":"Vietnamese","word":"vay mượn"}],"senses":[{"id":"1","glosses":["To take and use something belonging to someone else with the intention of returning it."],"examples":[{"text":"Undergraduate students may borrow up to twelve books for three weeks."}]}]}'
  ),
  (
    'undergraduate',
    'undergraduate',
    'noun',
    '{"word":"undergraduate","pos":"noun","sounds":[{"ipa":"/ˌʌn.dəˈɡrædʒ.u.ət/","tags":["UK"]},{"ipa":"/ˌʌn.dɚˈɡrædʒ.u.ət/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sinh viên đại học"}],"senses":[{"id":"1","glosses":["A university student who has not yet completed a first bachelor''s degree."],"examples":[{"text":"Every undergraduate receives an orientation tour during the first week of term."}]}]}'
  ),
  (
    'quiet',
    'quiet',
    'adjective',
    '{"word":"quiet","pos":"adjective","sounds":[{"ipa":"/ˈkwaɪ.ət/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"yên tĩnh"},{"code":"vi","lang":"Vietnamese","word":"im lặng"}],"senses":[{"id":"1","glosses":["Making little or no noise; calm and free from disturbance."],"examples":[{"text":"The quiet study floor remains open until ten in the evening on weekdays."}]}]}'
  ),
  (
    'weekdays',
    'weekdays',
    'noun',
    '{"word":"weekdays","pos":"noun","sounds":[{"ipa":"/ˈwiːk.deɪz/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"các ngày trong tuần"}],"senses":[{"id":"1","glosses":["Plural of weekday: the days of the week from Monday to Friday, excluding the weekend."],"examples":[{"text":"Commuter trains run every ten minutes on weekdays."}]}]}'
  ),
  (
    'policy',
    'policy',
    'noun',
    '{"word":"policy","pos":"noun","sounds":[{"ipa":"/ˈpɒl.ə.si/","tags":["UK"]},{"ipa":"/ˈpɑː.lə.si/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"chính sách"}],"senses":[{"id":"1","glosses":["A formal set of principles or rules adopted by a government, institution, or organization."],"examples":[{"text":"Clear environmental policy encourages firms to invest in clean manufacturing."}]}]}'
  ),
  (
    'congestion',
    'congestion',
    'noun',
    '{"word":"congestion","pos":"noun","sounds":[{"ipa":"/kənˈdʒes.tʃən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"tắc nghẽn"},{"code":"vi","lang":"Vietnamese","word":"ùn tắc giao thông"}],"senses":[{"id":"1","glosses":["The state of being overcrowded or blocked, especially with excessive road traffic."],"examples":[{"text":"Expanding bus lanes is an effective way to ease city-centre traffic congestion."}]}]}'
  ),
  (
    'transport',
    'transport',
    'noun',
    '{"word":"transport","pos":"noun","sounds":[{"ipa":"/ˈtræn.spɔːt/","tags":["UK"]},{"ipa":"/ˈtræn.spɔːrt/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"giao thông vận tải"},{"code":"vi","lang":"Vietnamese","word":"phương tiện đi lại"}],"senses":[{"id":"1","glosses":["A system or means of carrying people or goods from one place to another."],"examples":[{"text":"Affordable public transport reduces household dependence on private vehicles."}]}]}'
  ),
  (
    'climate',
    'climate',
    'noun',
    '{"word":"climate","pos":"noun","sounds":[{"ipa":"/ˈklaɪ.mət/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"khí hậu"}],"senses":[{"id":"1","glosses":["The general weather conditions prevailing in an area over a long period."],"examples":[{"text":"Changing climate patterns have forced farmers to adopt drought-resistant crops."}]}]}'
  ),
  (
    'emission',
    'emission',
    'noun',
    '{"word":"emission","pos":"noun","sounds":[{"ipa":"/ɪˈmɪʃ.ən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"khí thải"},{"code":"vi","lang":"Vietnamese","word":"sự phát thải"}],"senses":[{"id":"1","glosses":["The production and release of gas, heat, or radiation, especially carbon dioxide."],"examples":[{"text":"Stricter standards aim to curb carbon emission across heavy industry."}]}]}'
  ),
  (
    'pollution',
    'pollution',
    'noun',
    '{"word":"pollution","pos":"noun","sounds":[{"ipa":"/pəˈluː.ʃən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự ô nhiễm"}],"senses":[{"id":"1","glosses":["The introduction of harmful substances or contaminants into the natural environment."],"examples":[{"text":"Air pollution in dense metropolitan areas poses serious public health risks."}]}]}'
  ),
  (
    'innovation',
    'innovation',
    'noun',
    '{"word":"innovation","pos":"noun","sounds":[{"ipa":"/ˌɪn.əˈveɪ.ʃən/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự đổi mới"},{"code":"vi","lang":"Vietnamese","word":"sáng kiến"}],"senses":[{"id":"1","glosses":["The creation and application of new ideas, methods, or technologies."],"examples":[{"text":"Technological innovation has transformed how learners access academic resources."}]}]}'
  ),
  (
    'research',
    'research',
    'noun',
    '{"word":"research","pos":"noun","sounds":[{"ipa":"/rɪˈsɜːtʃ/","tags":["UK"]},{"ipa":"/ˈriː.sɝːtʃ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nghiên cứu"}],"senses":[{"id":"1","glosses":["Systematic investigation and study of materials and sources to establish facts and reach conclusions."],"examples":[{"text":"Recent research indicates that regular sleep improves memory retention."}]}]}'
  ),
  (
    'evidence',
    'evidence',
    'noun',
    '{"word":"evidence","pos":"noun","sounds":[{"ipa":"/ˈev.ɪ.dəns/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"bằng chứng"},{"code":"vi","lang":"Vietnamese","word":"chứng cứ"}],"senses":[{"id":"1","glosses":["Available facts, data, or observations indicating whether a belief or claim is valid."],"examples":[{"text":"Strong academic essays support every claim with clear evidence."}]}]}'
  ),
  (
    'analysis',
    'analysis',
    'noun',
    '{"word":"analysis","pos":"noun","sounds":[{"ipa":"/əˈnæl.ə.sɪs/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự phân tích"}],"senses":[{"id":"1","glosses":["Detailed examination of the elements, patterns, or structure of something."],"examples":[{"text":"A careful analysis of the chart reveals a steady shift toward renewable power."}]}]}'
  ),
  (
    'strategy',
    'strategy',
    'noun',
    '{"word":"strategy","pos":"noun","sounds":[{"ipa":"/ˈstræt.ə.dʒi/","tags":["UK"]},{"ipa":"/ˈstræt̬.ə.dʒi/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"chiến lược"}],"senses":[{"id":"1","glosses":["A planned course of action designed to achieve a long-term or overall goal."],"examples":[{"text":"Skimming topic sentences first is an effective IELTS Reading strategy."}]}]}'
  ),
  (
    'economy',
    'economy',
    'noun',
    '{"word":"economy","pos":"noun","sounds":[{"ipa":"/ɪˈkɒn.ə.mi/","tags":["UK"]},{"ipa":"/ɪˈkɑː.nə.mi/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"nền kinh tế"}],"senses":[{"id":"1","glosses":["The system of production, trade, and consumption of goods and services in a country or region."],"examples":[{"text":"Small businesses play a vital role in strengthening the local economy."}]}]}'
  ),
  (
    'education',
    'education',
    'noun',
    '{"word":"education","pos":"noun","sounds":[{"ipa":"/ˌedʒ.ʊˈkeɪ.ʃən/","tags":["UK"]},{"ipa":"/ˌedʒ.əˈkeɪ.ʃən/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"giáo dục"}],"senses":[{"id":"1","glosses":["The process of teaching, learning, and acquiring knowledge, skills, and values."],"examples":[{"text":"Public investment in higher education fosters long-term social mobility."}]}]}'
  ),
  (
    'health',
    'health',
    'noun',
    '{"word":"health","pos":"noun","sounds":[{"ipa":"/helθ/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sức khỏe"},{"code":"vi","lang":"Vietnamese","word":"y tế"}],"senses":[{"id":"1","glosses":["The state of physical, mental, and social well-being, free from illness or injury."],"examples":[{"text":"Preventive medicine significantly reduces long-term health expenditure."}]}]}'
  ),
  (
    'technology',
    'technology',
    'noun',
    '{"word":"technology","pos":"noun","sounds":[{"ipa":"/tekˈnɒl.ə.dʒi/","tags":["UK"]},{"ipa":"/tekˈnɑː.lə.dʒi/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"công nghệ"}],"senses":[{"id":"1","glosses":["The application of scientific knowledge for practical purposes, especially in industry and daily life."],"examples":[{"text":"Digital technology enables remote learners to practise speaking with instant feedback."}]}]}'
  ),
  (
    'environment',
    'environment',
    'noun',
    '{"word":"environment","pos":"noun","sounds":[{"ipa":"/ɪnˈvaɪ.rən.mənt/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"môi trường"}],"senses":[{"id":"1","glosses":["The natural world or surrounding conditions in which people, animals, and plants live."],"examples":[{"text":"Reducing single-use plastics helps protect the marine environment."}]}]}'
  ),
  (
    'culture',
    'culture',
    'noun',
    '{"word":"culture","pos":"noun","sounds":[{"ipa":"/ˈkʌl.tʃər/","tags":["UK"]},{"ipa":"/ˈkʌl.tʃɚ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"văn hóa"}],"senses":[{"id":"1","glosses":["The customs, arts, beliefs, and social practices of a particular society or group."],"examples":[{"text":"Modern coffee culture blends centuries-old traditions with specialty brewing."}]}]}'
  ),
  (
    'heritage',
    'heritage',
    'noun',
    '{"word":"heritage","pos":"noun","sounds":[{"ipa":"/ˈher.ɪ.tɪdʒ/","tags":["UK"]},{"ipa":"/ˈher.ɪ.t̬ɪdʒ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"di sản"}],"senses":[{"id":"1","glosses":["Valued buildings, traditions, and cultural achievements passed down from earlier generations."],"examples":[{"text":"Preserving historic districts safeguards a city''s architectural heritage."}]}]}'
  ),
  (
    'global',
    'global',
    'adjective',
    '{"word":"global","pos":"adjective","sounds":[{"ipa":"/ˈɡləʊ.bəl/","tags":["UK"]},{"ipa":"/ˈɡloʊ.bəl/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"toàn cầu"}],"senses":[{"id":"1","glosses":["Relating to, affecting, or encompassing the whole world."],"examples":[{"text":"Global cooperation is essential to curb greenhouse gas emissions."}]}]}'
  ),
  (
    'population',
    'population',
    'noun',
    '{"word":"population","pos":"noun","sounds":[{"ipa":"/ˌpɒp.jəˈleɪ.ʃən/","tags":["UK"]},{"ipa":"/ˌpɑːp.jəˈleɪ.ʃən/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"dân số"},{"code":"vi","lang":"Vietnamese","word":"quần thể"}],"senses":[{"id":"1","glosses":["All the inhabitants of a particular city, country, or geographical area."],"examples":[{"text":"An aging population places greater pressure on healthcare systems."}]}]}'
  ),
  (
    'growth',
    'growth',
    'noun',
    '{"word":"growth","pos":"noun","sounds":[{"ipa":"/ɡrəʊθ/","tags":["UK"]},{"ipa":"/ɡroʊθ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự tăng trưởng"},{"code":"vi","lang":"Vietnamese","word":"sự phát triển"}],"senses":[{"id":"1","glosses":["The process of increasing in size, number, value, or economic output."],"examples":[{"text":"Rapid urban growth demands careful planning of water and power supplies."}]}]}'
  ),
  (
    'trend',
    'trend',
    'noun',
    '{"word":"trend","pos":"noun","sounds":[{"ipa":"/trend/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"xu hướng"}],"senses":[{"id":"1","glosses":["A general direction in which data, behaviour, or conditions are developing or changing."],"examples":[{"text":"The chart illustrates an upward trend in remote employment since 2020."}]}]}'
  ),
  (
    'average',
    'average',
    'noun',
    '{"word":"average","pos":"noun","sounds":[{"ipa":"/ˈæv.ər.ɪdʒ/","tags":["UK"]},{"ipa":"/ˈæv.ɚ.ɪdʒ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"mức trung bình"},{"code":"vi","lang":"Vietnamese","word":"số bình quân"}],"senses":[{"id":"1","glosses":["A number expressing the central or typical value in a set of data, calculated as the sum divided by the count."],"examples":[{"text":"Household electricity usage fell below the national average last winter."}]}]}'
  ),
  (
    'decline',
    'decline',
    'noun',
    '{"word":"decline","pos":"noun","sounds":[{"ipa":"/dɪˈklaɪn/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"sự suy giảm"},{"code":"vi","lang":"Vietnamese","word":"sự giảm sút"}],"senses":[{"id":"1","glosses":["A gradual and continuous decrease in quality, quantity, or importance."],"examples":[{"text":"Steep declines in battery costs accelerated clean-energy deployment."}]}]}'
  ),
  (
    'increase',
    'increase',
    'verb',
    '{"word":"increase","pos":"verb","sounds":[{"ipa":"/ɪnˈkriːs/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"tăng lên"},{"code":"vi","lang":"Vietnamese","word":"gia tăng"}],"senses":[{"id":"1","glosses":["To become or make greater in size, amount, intensity, or degree."],"examples":[{"text":"Online university enrolments continue to increase every academic year."}]}]}'
  ),
  (
    'significant',
    'significant',
    'adjective',
    '{"word":"significant","pos":"adjective","sounds":[{"ipa":"/sɪɡˈnɪf.ɪ.kənt/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"đáng kể"},{"code":"vi","lang":"Vietnamese","word":"quan trọng"}],"senses":[{"id":"1","glosses":["Sufficiently large or important to be worthy of attention or have a noticeable effect."],"examples":[{"text":"There was a significant drop in commuter car trips after the rail line opened."}]}]}'
  ),
  (
    'despite',
    'despite',
    'preposition',
    '{"word":"despite","pos":"preposition","sounds":[{"ipa":"/dɪˈspaɪt/","tags":["UK","US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"mặc dù"},{"code":"vi","lang":"Vietnamese","word":"bất chấp"}],"senses":[{"id":"1","glosses":["Without being affected by; followed by a noun phrase or gerund rather than a full clause."],"examples":[{"text":"Despite these innovations, the fundamental appeal of coffee remains unchanged."}]}]}'
  ),
  (
    'although',
    'although',
    'conjunction',
    '{"word":"although","pos":"conjunction","sounds":[{"ipa":"/ɔːlˈðəʊ/","tags":["UK"]},{"ipa":"/ɑːlˈðoʊ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"mặc dù"},{"code":"vi","lang":"Vietnamese","word":"dẫu cho"}],"senses":[{"id":"1","glosses":["In spite of the fact that; introduces a full subordinate clause with a subject and verb."],"examples":[{"text":"Although tuition fees rose, international student enrolment kept growing."}]}]}'
  ),
  (
    'whereas',
    'whereas',
    'conjunction',
    '{"word":"whereas","pos":"conjunction","sounds":[{"ipa":"/ˌweərˈæz/","tags":["UK"]},{"ipa":"/ˌwerˈæz/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"trong khi đó"},{"code":"vi","lang":"Vietnamese","word":"trái lại"}],"senses":[{"id":"1","glosses":["In contrast or comparison with the fact that; used to highlight a direct contrast between two clauses."],"examples":[{"text":"Solar output surged by forty percent, whereas coal consumption declined steadily."}]}]}'
  ),
  (
    'however',
    'however',
    'adverb',
    '{"word":"however","pos":"adverb","sounds":[{"ipa":"/haʊˈev.ər/","tags":["UK"]},{"ipa":"/haʊˈev.ɚ/","tags":["US"]}],"translations":[{"code":"vi","lang":"Vietnamese","word":"tuy nhiên"},{"code":"vi","lang":"Vietnamese","word":"nhưng mà"}],"senses":[{"id":"1","glosses":["Used to introduce a statement that contrasts with or qualifies something previously said."],"examples":[{"text":"Critics expected high costs; however, battery prices fell steeply over the past decade."}]}]}'
  )
) AS v(word_norm, word, pos, data)
WHERE NOT EXISTS (
  SELECT 1 FROM dictionary d WHERE d."WordNorm" = v.word_norm AND d."Pos" = v.pos
);

COMMIT;
